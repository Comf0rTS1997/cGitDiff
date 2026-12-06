using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Operations;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Shell;

public sealed class ShellAutoFetchTests : IDisposable
{
    private readonly ShellTestHost host = new();
    private readonly ManualTimeProvider time = new();
    private readonly OperationRunner runner;
    private readonly ShellAutoFetch autoFetch;

    public ShellAutoFetchTests()
    {
        runner = new OperationRunner(host.Workspace, host.Dialogs, host.Toasts, new FakeAutostash(), new FakeUiDispatcher());
        autoFetch = new ShellAutoFetch(host.Settings.Store, host.Workspace, host.Gate, host.Monitor, runner, host.SyncService, new FakeUiDispatcher(), time, host.Toasts);
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));
    }

    public void Dispose()
    {
        autoFetch.Dispose();
        host.Dispose();
    }

    private void SetMinutes(int minutes)
    {
        host.Settings.Store.Update<SettingsGit>(current => current with { AutoFetchMinutes = minutes });
    }

    [Fact]
    public void WhileTheIntervalIsOff_NoTimerRuns()
    {
        autoFetch.Start();

        Assert.Empty(time.Timers);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(15)]
    [InlineData(30)]
    public void TheTimerRunsAtTheSavedInterval(int minutes)
    {
        SetMinutes(minutes);

        autoFetch.Start();

        Assert.Equal(TimeSpan.FromMinutes(minutes), Assert.Single(time.Timers).Period);
    }

    [Fact]
    public void ChangingTheInterval_ReplacesTheTimer_AndOffStopsIt()
    {
        SetMinutes(5);
        autoFetch.Start();

        SetMinutes(15);
        SetMinutes(0);

        Assert.Equal([true, true], time.Timers.Select(timer => timer.IsDisposed));
        Assert.Equal(2, time.Timers.Count);
    }

    [Fact]
    public void ATick_FetchesAllRemotesWithThePruneSetting_AndRefreshesTheRefs()
    {
        SetMinutes(5);
        autoFetch.Start();

        time.Timers[0].Fire();

        Assert.Equal([new cGitDiff.Core.Sync.SyncFetchRequest(null, true) { NonInteractive = true }], host.SyncService.Fetches);
        Assert.Contains(RepoChangeFlags.Refs, host.Workspace.Refreshes);
    }

    [Fact]
    public async Task WhileBisecting_ItDoesNotFetch()
    {
        host.Gate.SetMode(AppMode.Bisect);

        Assert.False(await autoFetch.FetchOnceAsync());
        Assert.Empty(host.SyncService.Fetches);
    }

    [Fact]
    public async Task WhileAnOperationRuns_ItDoesNotFetch()
    {
        var release = new TaskCompletionSource();
        var running = runner.RunAsync(new OperationRequest<bool>("Push", async (_, _) =>
        {
            await release.Task;
            return true;
        }, RepoChangeFlags.None));

        Assert.False(await autoFetch.FetchOnceAsync());

        release.SetResult();
        await running;
        Assert.True(await autoFetch.FetchOnceAsync());
    }

    [Fact]
    public async Task WithoutARemote_ItDoesNotFetch()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("main", null, 0, 0) with { Remotes = [] });

        Assert.False(await autoFetch.FetchOnceAsync());
    }

    [Fact]
    public async Task AFailedFetch_IsReportedAsFalse_NotThrown_AndTheNextOneStillRuns()
    {
        host.SyncService.FailWith = new GitError(["fetch"], 128, "fatal: unable to access");

        Assert.False(await autoFetch.FetchOnceAsync());

        host.SyncService.FailWith = null;
        Assert.True(await autoFetch.FetchOnceAsync());
    }

    [Fact]
    public async Task ABackgroundFetch_ShowsInTheStatusBarWithCancel_AndCancelEndsItQuietly()
    {
        host.SyncService.BlockFetchUntilCancelled = true;

        var fetching = autoFetch.FetchOnceAsync();

        Assert.Equal("Fetch (background)", runner.Current?.Label);
        runner.Current!.CancelCommand.Execute(null);
        Assert.False(await fetching);
        Assert.Null(runner.Current);
        Assert.Empty(host.Dialogs.Errors);
        Assert.Empty(host.Toasts.Toasts);
    }

    [Fact]
    public async Task WhileABackgroundFetchRuns_AnotherTickIsSkipped_SoTheyNeverOverlap()
    {
        host.SyncService.BlockFetchUntilCancelled = true;
        var first = autoFetch.FetchOnceAsync();

        Assert.False(await autoFetch.FetchOnceAsync());
        Assert.Single(host.SyncService.Fetches);

        runner.Current!.CancelCommand.Execute(null);
        await first;
    }

    [Fact]
    public async Task ClosingTheWindow_CancelsARunningBackgroundFetch()
    {
        host.SyncService.BlockFetchUntilCancelled = true;
        var fetching = autoFetch.FetchOnceAsync();

        autoFetch.Dispose();

        Assert.False(await fetching);
        Assert.Empty(host.Dialogs.Errors);
    }

    [Fact]
    public async Task AFailure_IsToastedOncePerCause_AndNeverOpensADialog()
    {
        host.SyncService.FailWith = new GitError(["fetch"], 128, "fatal: unable to access 'https://host/x.git'");

        await autoFetch.FetchOnceAsync();
        await autoFetch.FetchOnceAsync();

        Assert.Empty(host.Dialogs.Errors);
        Assert.Contains("unable to access", Assert.Single(host.Toasts.Toasts).Text);

        host.SyncService.FailWith = null;
        await autoFetch.FetchOnceAsync();
        host.SyncService.FailWith = new GitError(["fetch"], 128, "fatal: unable to access 'https://host/x.git'");
        await autoFetch.FetchOnceAsync();

        Assert.Equal(2, host.Toasts.Toasts.Count);
    }
}
