using System.IO;
using System.Runtime.CompilerServices;
using cGitDiff.AppModes;
using cGitDiff.SingleInstance;

namespace cGitDiff;

/// <summary>Entry point: runs a command-line mode, or hands the arguments to a running instance, before any WPF application type loads.</summary>
public static class AppProgram
{
    private const int ForwardedExitCode = 0;

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            return Start(args);
        }
        catch (Exception exception)
        {
            // Top-level boundary before the app exists: whatever escapes is reported and ends the process, never swallowed.
            ReportStartupCrash(exception);
            return App.CrashExitCode;
        }
    }

    private static int Start(string[] args)
    {
        var modes = AppModeRegistry.CreateDefault();
        var environmentMode = Environment.GetEnvironmentVariable(AppModeRegistry.ModeVariable);
        if (modes.TryRun(args, environmentMode, out var exitCode))
        {
            return exitCode;
        }

        var launch = PrepareLaunch(args);
        return launch is null ? ForwardedExitCode : Run(launch);
    }

    /// <summary>Null when a running instance took the arguments; otherwise what this process starts with.</summary>
    private static AppLaunch? PrepareLaunch(IEnumerable<string> args)
    {
        var paths = ResolvePaths(args);
        var coordinator = new SingleInstanceCoordinator(AppIdentity.Name);
        if (coordinator.TryBecomePrimary())
        {
            return new AppLaunch(coordinator, paths);
        }

        var forwarded = coordinator.TryForward(paths);
        coordinator.Dispose();

        // No instance answered, so this one starts on its own rather than dropping the paths.
        return forwarded ? null : new AppLaunch(null, paths);
    }

    private static List<string> ResolvePaths(IEnumerable<string> args)
    {
        // Full paths, because the primary instance runs in a different working directory.
        return args.Where(arg => !string.IsNullOrWhiteSpace(arg)).Select(path => Path.GetFullPath(path)).ToList();
    }

    // Kept out of Main, so a forwarding launch never loads the application type and its resources.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run(AppLaunch launch)
    {
        var app = new App(launch.Coordinator, launch.Paths);
        app.InitializeComponent();
        return app.Run();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ReportStartupCrash(Exception exception)
    {
        App.ReportCrash(App.StartupSource, exception);
    }

    private sealed record AppLaunch(SingleInstanceCoordinator? Coordinator, IReadOnlyList<string> Paths);
}
