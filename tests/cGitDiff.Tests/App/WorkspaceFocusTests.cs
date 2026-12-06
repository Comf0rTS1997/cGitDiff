using cGitDiff.Core.Repo;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.App;

public sealed class WorkspaceFocusTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Immediately = TimeSpan.FromSeconds(1);

    private readonly string folder = TempDirectory.Create("workspace");
    private readonly GitTestContext git = GitTestContext.Shared;
    private readonly TempRepo repo = TempRepo.Init();
    private readonly SettingsHolder settings;
    private readonly WorkspaceFocus workspace;

    public WorkspaceFocusTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        settings = new SettingsHolder(folder);
        workspace = new WorkspaceFocus(git.Locator, new RepoWatcherFactory(), new FakeUiDispatcher(), settings.Store, TimeProvider.System);
    }

    public void Dispose()
    {
        workspace.Dispose();
        settings.Dispose();
        repo.Dispose();
        TempDirectory.Delete(folder);
    }

    [Fact]
    public async Task SwitchTo_FocusesTheWorktree_RaisesFocusChanged_AndRecordsItAsRecent()
    {
        var focusChanges = 0;
        workspace.FocusChanged += (_, _) => focusChanges++;

        await workspace.SwitchToAsync(repo.Path, CancellationToken.None);

        Assert.NotNull(workspace.Repo);
        Assert.Equal(WorkspaceKeys.ForWorktree(repo.Path), workspace.WorktreeKey);
        Assert.Equal(1, focusChanges);
        Assert.Equal(workspace.Repo.WorktreeRoot, settings.Store.Get<ShellSettings>().RecentRepositories[0].Path);
    }

    [Fact]
    public async Task ARefreshRequest_IsRaisedAtOnce_NotAfterTheDebounceOfFileEvents()
    {
        using var slow = new WorkspaceFocus(git.Locator, new SlowWatcherFactory(), new FakeUiDispatcher(), settings.Store, TimeProvider.System);
        await slow.SwitchToAsync(repo.Path, CancellationToken.None);
        var raised = new TaskCompletionSource<RepoChangedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        slow.RepositoryChanged += (_, e) => raised.TrySetResult(e);

        slow.RequestRefresh(RepoChangeFlags.Refs | RepoChangeFlags.Index);

        // Without the immediate path the event would come when the watcher's 2 s maximum wait ends.
        RepoChangedEventArgs args = await raised.Task.WaitAsync(Immediately);
        Assert.Equal(RepoChangeFlags.Refs | RepoChangeFlags.Index, args.Flags);
    }

    [Fact]
    public async Task SwitchingToTheFocusedWorktreeAgain_DoesNothing()
    {
        await workspace.SwitchToAsync(repo.Path, CancellationToken.None);
        var focusChanges = 0;
        workspace.FocusChanged += (_, _) => focusChanges++;

        await workspace.SwitchToAsync(Path.Combine(repo.Path, "."), CancellationToken.None);

        Assert.Equal(0, focusChanges);
    }

    [Fact]
    public async Task SwitchTo_ANonRepository_ThrowsAPlainGitError_AndKeepsTheFocus()
    {
        await workspace.SwitchToAsync(repo.Path, CancellationToken.None);
        var plain = TempDirectory.Create("plain");
        try
        {
            var error = await Assert.ThrowsAsync<GitError>(() => workspace.SwitchToAsync(plain, CancellationToken.None));

            Assert.StartsWith("This folder is not a Git repository", error.Message);
            Assert.NotNull(workspace.Repo);
        }
        finally
        {
            TempDirectory.Delete(plain);
        }
    }

    [Fact]
    public async Task Close_DropsTheFocus()
    {
        await workspace.SwitchToAsync(repo.Path, CancellationToken.None);
        var focusChanges = 0;
        workspace.FocusChanged += (_, _) => focusChanges++;

        workspace.Close();
        workspace.Close();

        Assert.Null(workspace.Repo);
        Assert.Null(workspace.WorktreeKey);
        Assert.Equal(1, focusChanges);
    }

    [Fact]
    public async Task RequestRefresh_RaisesRepositoryChangedWithTheFlags_ThroughTheWatcher()
    {
        await workspace.SwitchToAsync(repo.Path, CancellationToken.None);
        var received = new TaskCompletionSource<RepoChangeFlags>(TaskCreationOptions.RunContinuationsAsynchronously);
        workspace.RepositoryChanged += (_, e) => received.TrySetResult(e.Flags);

        workspace.RequestRefresh(RepoChangeFlags.Refs);

        Assert.Equal(RepoChangeFlags.Refs, await received.Task.WaitAsync(Patience));
    }

    [Fact]
    public async Task ChangesInTheWorktree_ReachRepositoryChanged()
    {
        await workspace.SwitchToAsync(repo.Path, CancellationToken.None);
        var received = new TaskCompletionSource<RepoChangeFlags>(TaskCreationOptions.RunContinuationsAsynchronously);
        workspace.RepositoryChanged += (_, e) => received.TrySetResult(e.Flags);

        File.WriteAllText(Path.Combine(repo.Path, "b.txt"), "new\n");

        var flags = await received.Task.WaitAsync(Patience);
        Assert.True(flags.HasFlag(RepoChangeFlags.WorkingTree));
    }

    private sealed class SlowWatcherFactory : IRepoWatcherFactory
    {
        public RepoWatcher Create(RepoContext repo)
        {
            return new RepoWatcher(repo, TimeSpan.FromSeconds(30));
        }
    }
}
