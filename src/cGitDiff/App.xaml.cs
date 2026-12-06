using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using cGitDiff.Core.Git;
using cGitDiff.SingleInstance;
using cGitDiff.Settings;
using cGitDiff.Themes;
using cGitDiff.Windowing;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff;

public partial class App : Application
{
    internal const string StartupSource = "Startup";
    internal const int CrashExitCode = 1;

    private const string CrashLogFileName = "crash.log";
    private const string CrashTimestampFormat = "yyyy-MM-dd HH:mm:ss zzz";
    private const string OpenRequestSource = "Open request";
    private const string DispatcherSource = "Dispatcher";
    private const string DomainSource = "AppDomain";
    private const string BackgroundTaskSource = "Background task";
    private const string GitMissingTitle = "Git was not found";
    private const int MaxCrashLogCharacters = 256 * 1024;

    private readonly SingleInstanceCoordinator? coordinator;
    private readonly IReadOnlyList<string> startupPaths;
    private readonly TaskCompletionSource windowsStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IServiceProvider? serviceProvider;
    private WindowingService? windows;

    /// <summary>Takes the coordinator already made primary, or none when no running instance answered; paths are full paths.</summary>
    public App(SingleInstanceCoordinator? coordinator, IReadOnlyList<string> startupPaths)
    {
        this.coordinator = coordinator;
        this.startupPaths = startupPaths;
        if (coordinator is null)
        {
            return;
        }

        // Requests are marshalled onto the dispatcher, so they run once it pumps and then wait for the first window.
        coordinator.OpenRequested += OnOpenRequested;
        coordinator.StartServing();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterCrashHandlers();
        _ = RunGuardedAsync(StartAsync, StartupSource);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        coordinator?.Dispose();

        // The provider owns the settings store, which saves what is pending when it is disposed.
        (serviceProvider as IDisposable)?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Shows the reason for a crash and where its details were logged; callable before the app exists.</summary>
    internal static void ReportCrash(string source, Exception exception)
    {
        var logNote = WriteCrashLog(source, exception);
        var text = $"{exception.Message}{Environment.NewLine}{Environment.NewLine}{logNote}";
        MessageBox.Show(text, AppIdentity.Name, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private async Task StartAsync()
    {
        var provider = AppComposition.Build();
        serviceProvider = provider;
        var store = provider.GetRequiredService<SettingsStore>();
        store.SaveFailed += OnSettingsSaveFailed;
        store.Unreadable += OnSettingsUnreadable;
        provider.GetRequiredService<IThemeService>().Start();
        provider.GetRequiredService<ThemeCodeFont>().Start();
        var git = provider.GetRequiredService<SettingsGitApplier>();
        git.Start();
        windows = provider.GetRequiredService<WindowingService>();

        var probe = ProbeGitAsync(git);
        await OpenStartupWindowsAsync(windows);
        windowsStarted.SetResult();
        await probe;
    }

    private async Task OpenStartupWindowsAsync(WindowingService windowService)
    {
        foreach (var path in startupPaths)
        {
            await windowService.OpenShellAsync(path);
        }

        // Without a window the app would stay alive unseen, so a start that opened none shows the welcome page.
        if (Windows.Count == 0)
        {
            windowService.ShowShellOrActivate();
        }
    }

    private static async Task ProbeGitAsync(SettingsGitApplier git)
    {
        try
        {
            await git.ProbeAsync(CancellationToken.None);
        }
        catch (GitError error)
        {
            MessageBox.Show(error.Message, GitMissingTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnSettingsSaveFailed(object? sender, Exception exception)
    {
        Dispatcher.InvokeAsync(() => MessageBox.Show($"The settings could not be saved: {exception.Message}", AppIdentity.Name, MessageBoxButton.OK, MessageBoxImage.Warning));
    }

    private void OnSettingsUnreadable(object? sender, SettingsUnreadableNotice notice)
    {
        Dispatcher.InvokeAsync(() => MessageBox.Show(notice.Describe(), AppIdentity.Name, MessageBoxButton.OK, MessageBoxImage.Warning));
    }

    private void OnOpenRequested(object? sender, IReadOnlyList<string> arguments)
    {
        _ = Dispatcher.InvokeAsync(() => RunGuardedAsync(() => OpenForwardedAsync(arguments), OpenRequestSource));
    }

    private async Task OpenForwardedAsync(IReadOnlyList<string> arguments)
    {
        // Startup lets the dispatcher run once before the first window exists, so a request that arrives then waits for it.
        await windowsStarted.Task;
        if (windows is null)
        {
            return;
        }

        if (arguments.Count == 0)
        {
            windows.ShowShellOrActivate();
            return;
        }

        // Design section 4.1: a forwarded path switches the running window instead of opening a new one.
        foreach (var path in arguments)
        {
            await windows.OpenInRunningWindowAsync(path);
        }
    }

    private async Task RunGuardedAsync(Func<Task> action, string source)
    {
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            // Top-level boundary: whatever escapes is reported and ends the app, never swallowed.
            ReportCrash(source, exception);
            Shutdown(CrashExitCode);
        }
    }

    private void RegisterCrashHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Handled only so the app can shut down in order and save its settings; it never keeps running.
        e.Handled = true;
        ReportCrash(DispatcherSource, e.Exception);
        Shutdown(CrashExitCode);
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var exception = e.ExceptionObject as Exception
            ?? new InvalidOperationException($"A non-exception object was thrown: {e.ExceptionObject}");
        ReportCrash(DomainSource, exception);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();

        // The finalizer thread must not block on a message box, so the report is shown from the UI thread.
        _ = Dispatcher.InvokeAsync(() => ReportCrash(BackgroundTaskSource, e.Exception));
    }

    private static string WriteCrashLog(string source, Exception exception)
    {
        var logPath = Path.Combine(AppComposition.DataDirectory, CrashLogFileName);
        var timestamp = DateTimeOffset.Now.ToString(CrashTimestampFormat, CultureInfo.InvariantCulture);
        var entry = $"[{timestamp}] {source}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}";
        try
        {
            Directory.CreateDirectory(AppComposition.DataDirectory);
            AppCrashLog.Append(logPath, entry, MaxCrashLogCharacters);
            return $"Details were written to {logPath}.";
        }
        catch (Exception writeFailure) when (writeFailure is IOException or UnauthorizedAccessException)
        {
            return $"The crash log {logPath} could not be written: {writeFailure.Message}";
        }
    }
}
