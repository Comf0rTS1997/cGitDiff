using cGitDiff.AppModes;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Operations;
using cGitDiff.Platform;
using cGitDiff.Settings;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Shell;

/// <summary>Fetches in the background at the interval of the Git settings, but never while the user waits on another operation or a bisect.</summary>
public sealed class ShellAutoFetch : IDisposable
{
    private const string BackgroundLabel = "Fetch (background)";
    private const string FailedFormat = "The background fetch failed: {0}";

    private readonly ISettingsStore settings;
    private readonly IWorkspace workspace;
    private readonly IAppModeGate gate;
    private readonly IShellRepoMonitor monitor;
    private readonly IOperationRunner runner;
    private readonly ISyncService sync;
    private readonly IPlatformUiDispatcher dispatcher;
    private readonly TimeProvider time;
    private readonly IToastService toasts;
    private readonly CancellationTokenSource shutdown = new();
    private ITimer? timer;
    private string? lastFailure;
    private int disposed;

    public ShellAutoFetch(
        ISettingsStore settings,
        IWorkspace workspace,
        IAppModeGate gate,
        IShellRepoMonitor monitor,
        IOperationRunner runner,
        ISyncService sync,
        IPlatformUiDispatcher dispatcher,
        TimeProvider time,
        IToastService toasts)
    {
        this.settings = settings;
        this.workspace = workspace;
        this.gate = gate;
        this.monitor = monitor;
        this.runner = runner;
        this.sync = sync;
        this.dispatcher = dispatcher;
        this.time = time;
        this.toasts = toasts;
    }

    /// <summary>Starts the timer for the saved interval and follows later changes of it; call once.</summary>
    public void Start()
    {
        Schedule();
        settings.Changed += OnSettingsChanged;
    }

    /// <summary>One background fetch, shown in the status bar like any operation; false when it was skipped or failed.</summary>
    public async Task<bool> FetchOnceAsync()
    {
        var repo = workspace.Repo;
        if (repo is null || !CanRun())
        {
            return false;
        }

        // Quiet: no credential prompt may open unasked, and a failure is a single toast per cause, not a dialog every interval.
        var request = new SyncFetchRequest(null, settings.Get<SettingsGit>().PruneOnFetch) { NonInteractive = true };
        OperationRunResult<bool> result;
        try
        {
            result = await runner.RunAsync(new OperationRequest<bool>(
                BackgroundLabel,
                async (progress, token) =>
                {
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, shutdown.Token);
                    await sync.FetchAsync(repo, request, progress, linked.Token);
                    return true;
                },
                RepoChangeFlags.Refs) { Silent = true, Repo = repo });
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
            // The window closed while the fetch ran, so there is nobody left to tell.
            return false;
        }

        ReportOnce(result);
        return result.IsSuccess;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1)
        {
            return;
        }

        settings.Changed -= OnSettingsChanged;
        shutdown.Cancel();
        timer?.Dispose();
        shutdown.Dispose();
    }

    private bool CanRun()
    {
        return gate.IsNormal && runner.Current is null && monitor.Current.HasRemote && !monitor.Current.State.IsInProgress;
    }

    private void ReportOnce(OperationRunResult<bool> result)
    {
        if (result.IsSuccess)
        {
            lastFailure = null;
            return;
        }

        if (result.Error is not { } error || error.Message == lastFailure)
        {
            return;
        }

        lastFailure = error.Message;
        toasts.Warning(string.Format(FailedFormat, error.Message));
    }

    private void Schedule()
    {
        timer?.Dispose();
        timer = null;
        var minutes = settings.Get<SettingsGit>().AutoFetchMinutes;
        if (minutes <= 0)
        {
            return;
        }

        var period = TimeSpan.FromMinutes(minutes);
        timer = time.CreateTimer(_ => dispatcher.Post(() => _ = FetchOnceAsync()), null, period, period);
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Affects<SettingsGit>())
        {
            Schedule();
        }
    }
}
