using cGitDiff.Tests.App;
using cGitDiff.Core.Repo;
using cGitDiff.Worktree;

namespace cGitDiff.Tests.Pickers;

public sealed class WorktreeActivityMonitorTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly FakeWorkspace workspace = new();
    private readonly FakeStatusService status = new();
    private readonly WorktreeActivityMonitor monitor;
    private readonly string linked;

    public WorktreeActivityMonitorTests()
    {
        repo.CommitFile("a.txt", "1", "init");
        repo.AddWorktree("wt", "feature", true);
        linked = Path.GetFullPath(repo.WorktreePath("wt"));
        workspace.Focus(TestAsync.Run(GitTestContext.Shared.OpenAsync(repo.Path)));
        monitor = new WorktreeActivityMonitor(
            workspace,
            new RepoWorktreeReader(GitTestContext.Shared.Clients),
            status,
            GitTestContext.Shared.Locator,
            new RepoStateReader(),
            new FakeToastService(),
            TimeProvider.System);
    }

    public void Dispose()
    {
        monitor.Dispose();
        repo.Dispose();
    }

    [Fact]
    public async Task Refresh_ListsTheRealWorktrees_AndCountsChangesOfEachOne()
    {
        status.SetChanges(linked, "a.txt", "b.txt");

        await monitor.RefreshAsync(true, CancellationToken.None);

        Assert.Equal(2, monitor.Worktrees.Count);
        Assert.Equal(2, monitor.Find(linked)!.ChangeCount);
        Assert.Equal(0, monitor.Find(repo.Path)!.ChangeCount);
        Assert.Equal(1, monitor.OtherBusyCount);
    }

    [Fact]
    public async Task TheRealStatusCounter_CountsTheEditsOfAnotherWorktree()
    {
        File.WriteAllText(Path.Combine(linked, "a.txt"), "edited");
        File.WriteAllText(Path.Combine(linked, "new.txt"), "untracked");
        using var real = new WorktreeActivityMonitor(
            workspace,
            new RepoWorktreeReader(GitTestContext.Shared.Clients),
            new cGitDiff.Core.Status.StatusService(GitTestContext.Shared.Clients),
            GitTestContext.Shared.Locator,
            new RepoStateReader(),
            new FakeToastService(),
            TimeProvider.System);

        await real.RefreshAsync(true, CancellationToken.None);

        Assert.Equal(2, real.Find(linked)!.ChangeCount);
        Assert.Equal(0, real.Find(repo.Path)!.ChangeCount);
        Assert.Equal(1, real.OtherBusyCount);
    }

    [Fact]
    public async Task ARemovedWorktree_StopsCountingTowardTheBadge_AtTheNextPoll()
    {
        status.SetChanges(linked, "a.txt");
        await monitor.RefreshAsync(true, CancellationToken.None);
        Assert.Equal(1, monitor.OtherBusyCount);

        repo.Git("worktree", "remove", "--force", linked);
        await monitor.RefreshAsync(false, CancellationToken.None);

        Assert.Equal(0, monitor.OtherBusyCount);
        Assert.Null(monitor.Find(linked));
        Assert.Single(monitor.Worktrees);
    }

    [Fact]
    public async Task AWorktreeWhoseFolderWasDeleted_StopsCountingTowardTheBadge_WhileGitStillListsIt()
    {
        status.SetChanges(linked, "a.txt");
        await monitor.RefreshAsync(true, CancellationToken.None);
        Assert.Equal(1, monitor.OtherBusyCount);

        Directory.Delete(linked, true);
        await monitor.RefreshAsync(false, CancellationToken.None);

        Assert.Equal(2, monitor.Worktrees.Count);
        Assert.False(monitor.Worktrees.Single(info => string.Equals(Path.GetFullPath(info.Path), linked, StringComparison.OrdinalIgnoreCase)).FolderExists);
        Assert.Equal(0, monitor.OtherBusyCount);
        Assert.Null(monitor.Find(linked));
    }

    [Fact]
    public async Task AWorktreeThatIsStillThere_KeepsItsLastKnownCount_BetweenPolls()
    {
        status.SetChanges(repo.Path, "dirty.txt");
        await monitor.RefreshAsync(true, CancellationToken.None);

        await monitor.RefreshAsync(false, CancellationToken.None);

        Assert.Equal(1, monitor.Find(repo.Path)!.ChangeCount);
    }

    [Fact]
    public async Task TheBadgeCount_LeavesOutTheFocusedWorktree_EvenWhenItIsBusy()
    {
        status.SetChanges(repo.Path, "dirty.txt");

        await monitor.RefreshAsync(true, CancellationToken.None);

        Assert.Equal(0, monitor.OtherBusyCount);
        Assert.True(monitor.Find(repo.Path)!.IsBusy);
    }

    [Fact]
    public async Task AnUnfinishedMerge_CountsAsWorkInProgress_EvenWithNoChangedFiles()
    {
        var gitDir = TestAsync.Run(GitTestContext.Shared.OpenAsync(linked)).GitDir;
        File.WriteAllText(Path.Combine(gitDir, "MERGE_HEAD"), PickerData.Id(7).ToString());

        await monitor.RefreshAsync(true, CancellationToken.None);

        Assert.Equal(RepoStateKind.Merge, monitor.Find(linked)!.State);
        Assert.Equal(1, monitor.OtherBusyCount);
    }

    [Fact]
    public async Task APollingRefresh_ReadsOnlyTheOtherWorktrees_AndKeepsWhatItKnewOfTheFocusedOne()
    {
        status.SetChanges(repo.Path, "dirty.txt");
        await monitor.RefreshAsync(true, CancellationToken.None);
        status.Reads.Clear();

        await monitor.RefreshAsync(false, CancellationToken.None);

        Assert.DoesNotContain(status.Reads, root => string.Equals(Path.GetFullPath(root), Path.GetFullPath(repo.Path), StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, monitor.Find(repo.Path)!.ChangeCount);
    }

    [Fact]
    public async Task AWorktreeWhoseFolderIsNotARepository_IsReportedWithItsError_NotSwallowed()
    {
        var bogus = TempDirectory.Create("not-a-repo");
        try
        {
            var reader = new FakeWorktreeReader();
            reader.Worktrees.Add(PickerData.Worktree(Path.GetFullPath(repo.Path), "main", true));
            reader.Worktrees.Add(PickerData.Worktree(bogus, "x", false));
            using var other = new WorktreeActivityMonitor(workspace, reader, status, GitTestContext.Shared.Locator, new RepoStateReader(), new FakeToastService(), TimeProvider.System);

            await other.RefreshAsync(true, CancellationToken.None);

            var failed = other.Find(bogus)!;
            Assert.NotNull(failed.Failure);
            Assert.Contains("not a Git repository", failed.Failure, StringComparison.OrdinalIgnoreCase);
            Assert.Null(other.Find(repo.Path)!.Failure);
        }
        finally
        {
            TempDirectory.Delete(bogus);
        }
    }

    [Fact]
    public async Task MovingTheFocus_ClearsWhatWasKnown()
    {
        await monitor.RefreshAsync(true, CancellationToken.None);

        workspace.Close();

        Assert.Empty(monitor.Worktrees);
        Assert.Null(monitor.Find(linked));
        Assert.Equal(0, monitor.OtherBusyCount);
    }
}
