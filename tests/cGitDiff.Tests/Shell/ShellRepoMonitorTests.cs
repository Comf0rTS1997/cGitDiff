using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Shell;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Shell;

public sealed class ShellRepoMonitorTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly FakeWorkspace workspace = new();
    private readonly FakeStatusService status = new();
    private readonly FakeLogService log = new();
    private readonly FakeToastService toasts = new();
    private readonly ShellRepoMonitor monitor;

    public ShellRepoMonitorTests()
    {
        var context = GitTestContext.Shared;
        monitor = new ShellRepoMonitor(workspace, status, new RepoStateReader(), new RepoOperationReader(context.Clients), log, context.Clients, toasts);
    }

    public void Dispose()
    {
        monitor.Dispose();
        repo.Dispose();
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 300 && !condition(); attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private async Task<RepoContext> FocusAsync()
    {
        var context = await GitTestContext.Shared.OpenAsync(repo.Path);
        workspace.Focus(context);
        await WaitForAsync(() => monitor.Current.HasRepo);
        return context;
    }

    private static StatusEntry Entry(string path, StatusConflictKind conflict)
    {
        return new StatusEntry(path, null, StatusCode.Modified, StatusCode.Modified, conflict, false, false);
    }

    [Fact]
    public async Task FocusingARepository_ReadsStatusHeadStateAndRemotes()
    {
        repo.Git("remote", "add", "origin", "https://example.com/a.git");
        status.Status = new StatusWorkingTree(
            new StatusBranchHeader("main", GitObjectId.Parse(ShellSnapshots.FirstId), "origin/main", 2, 1),
            [Entry("a.txt", StatusConflictKind.None), Entry("b.txt", StatusConflictKind.BothModified)]);

        await FocusAsync();

        var snapshot = monitor.Current;
        Assert.Equal("main", snapshot.Branch);
        Assert.Equal("origin/main", snapshot.Upstream);
        Assert.Equal((2, 1), (snapshot.Ahead, snapshot.Behind));
        Assert.Equal(2, snapshot.ChangeCount);
        Assert.Equal(["b.txt"], snapshot.ConflictPaths);
        Assert.Equal(["origin"], snapshot.Remotes);
        Assert.Equal("origin", snapshot.PushRemote);
        Assert.Equal("first commit", snapshot.Head?.Subject);
        Assert.Equal(RepoStateKind.None, snapshot.State.Kind);
    }

    [Fact]
    public async Task ALockedLinkedWorktree_ShowsItsReason_WhileTheMainWorktreeAndAnUnlockedOneAreNot()
    {
        repo.AddWorktree("linked", "side", true);
        var linkedPath = repo.WorktreePath("linked");
        repo.Git("worktree", "lock", "--reason", "on a USB stick", linkedPath);

        workspace.Focus(await GitTestContext.Shared.OpenAsync(linkedPath));
        await WaitForAsync(() => monitor.Current.HasRepo);
        Assert.True(monitor.Current.IsLocked);
        Assert.Equal("on a USB stick", monitor.Current.LockReason);

        repo.Git("worktree", "unlock", linkedPath);
        workspace.Focus(await GitTestContext.Shared.OpenAsync(linkedPath));
        await WaitForAsync(() => !monitor.Current.IsLocked);

        workspace.Focus(await GitTestContext.Shared.OpenAsync(repo.Path));
        await WaitForAsync(() => monitor.Current.Repo?.IsMainWorktree == true);
        Assert.False(monitor.Current.IsLocked);
    }

    [Fact]
    public async Task AnUpstreamThatIsGoneFromTheStatusHeader_ReachesTheSnapshot()
    {
        status.Status = new StatusWorkingTree(new StatusBranchHeader("feat", GitObjectId.Parse(ShellSnapshots.FirstId), "origin/feat", 0, 0) { UpstreamGone = true }, []);

        await FocusAsync();

        Assert.True(monitor.Current.UpstreamGone);
    }

    [Fact]
    public async Task AnUnbornBranch_HasNoHeadCommit()
    {
        log.Header = null;

        await FocusAsync();

        Assert.Null(monitor.Current.Head);
        Assert.True(monitor.Current.HasRepo);
    }

    [Fact]
    public async Task ARepositoryChange_ReadsTheStatusAgain_ButOnlyReReadsHeadAndRemotesWhenTheirFlagsSay()
    {
        await FocusAsync();
        var statusCalls = status.Calls;
        repo.Git("remote", "add", "origin", "https://example.com/a.git");
        var changed = 0;
        monitor.Changed += (_, _) => changed++;

        workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await WaitForAsync(() => changed == 1);

        Assert.Equal(statusCalls + 1, status.Calls);
        Assert.Empty(monitor.Current.Remotes);

        workspace.RequestRefresh(RepoChangeFlags.Config);
        await WaitForAsync(() => changed == 2);

        Assert.Equal(["origin"], monitor.Current.Remotes);
    }

    [Fact]
    public async Task ClosingTheRepository_ClearsTheSnapshot()
    {
        await FocusAsync();

        workspace.Close();

        Assert.False(monitor.Current.HasRepo);
    }

    [Fact]
    public async Task AFailedRead_KeepsTheOldSnapshot_AndWarnsOncePerMessage()
    {
        await FocusAsync();
        var failing = new FailingStatus();
        using var other = new ShellRepoMonitor(workspace, failing, new RepoStateReader(), new RepoOperationReader(GitTestContext.Shared.Clients), log, GitTestContext.Shared.Clients, toasts);

        workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await WaitForAsync(() => toasts.Toasts.Count > 0);
        workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await WaitForAsync(() => failing.Calls >= 2);

        // A read now also reads the head and the remotes with git, so the second failure needs a moment to arrive.
        await Task.Delay(TimeSpan.FromMilliseconds(750));

        Assert.True(monitor.Current.HasRepo);
        var warning = Assert.Single(toasts.Toasts);
        Assert.Contains("could not be read", warning.Text);
    }

    [Fact]
    public async Task ASupersededFirstRead_DoesNotLeaveTheHeadAndRemotesEmpty()
    {
        repo.Git("remote", "add", "origin", "https://example.com/a.git");
        status.FirstCallGate = new TaskCompletionSource();
        var context = await GitTestContext.Shared.OpenAsync(repo.Path);

        workspace.Focus(context);
        await WaitForAsync(() => status.Calls == 1);
        workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await WaitForAsync(() => monitor.Current.HasRepo);

        Assert.Equal(["origin"], monitor.Current.Remotes);
        Assert.Equal("first commit", monitor.Current.Head?.Subject);
    }

    [Fact]
    public async Task AReadThatFailsAfterTheOthersStarted_LeavesNoFaultedTaskUnobserved()
    {
        const string Marker = "shell-monitor-unobserved-marker";
        var unobserved = new List<string>();
        void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            lock (unobserved)
            {
                unobserved.AddRange(e.Exception.InnerExceptions.Select(inner => inner.Message));
            }
        }

        TaskScheduler.UnobservedTaskException += OnUnobserved;
        try
        {
            using var failing = new ShellRepoMonitor(workspace, new FailingStatus(Marker), new RepoStateReader(), new RepoOperationReader(GitTestContext.Shared.Clients), new FakeLogService { HeaderFailure = new GitError(["log"], 128, Marker) }, GitTestContext.Shared.Clients, toasts);
            workspace.Focus(await GitTestContext.Shared.OpenAsync(repo.Path));
            await WaitForAsync(() => toasts.Toasts.Count > 0);

            for (var round = 0; round < 3; round++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Task.Delay(20);
            }
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }

        lock (unobserved)
        {
            Assert.DoesNotContain(unobserved, message => message.Contains(Marker, StringComparison.Ordinal));
        }
    }

    private sealed class FailingStatus : IStatusService
    {
        private readonly string message;

        public FailingStatus()
            : this("fatal: index file corrupt")
        {
        }

        public FailingStatus(string message)
        {
            this.message = message;
        }

        public int Calls { get; private set; }

        public Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, CancellationToken cancellationToken) => GetStatusAsync(repo, StatusUntrackedMode.Normal, cancellationToken);

        public Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, StatusUntrackedMode untracked, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromException<StatusWorkingTree>(new GitError(["status"], 128, message));
        }
    }
}
