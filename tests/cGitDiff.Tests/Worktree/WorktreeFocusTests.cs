using cGitDiff.Core.Repo;
using cGitDiff.Tests.App;
using cGitDiff.Worktree;

namespace cGitDiff.Tests.Pickers;

/// <summary>Removing, moving or pruning a worktree must re-target every window that shows it, not only the acting one.</summary>
public sealed class WorktreeFocusTests : IDisposable
{
    private readonly WorktreeRepoFixture fixture = new();
    private readonly PickerTestKit other;

    public WorktreeFocusTests()
    {
        fixture.FocusMain();
        TestAsync.Run(Kit.Monitor.RefreshAsync(true, CancellationToken.None));
        other = new PickerTestKit(Kit.FocusBroker);
    }

    private PickerTestKit Kit => fixture.Kit;

    private string MainName => Path.GetFileName(fixture.MainPath);

    public void Dispose()
    {
        other.Dispose();
        fixture.Dispose();
    }

    private RepoWorktreeInfo Info(string path)
    {
        return Kit.Monitor.Worktrees.Single(info => string.Equals(Path.GetFullPath(info.Path), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RemovingAWorktree_MovesAnotherWindowThatShowsIt_ToTheMainWorktree()
    {
        other.Workspace.Focus(fixture.Linked);

        await Kit.WorktreeActions.RemoveAsync(Info(fixture.LinkedPath));

        Assert.Equal(MainName, other.Workspace.Repo!.DisplayName);
        Assert.Single(Kit.Worktrees.Calls);
    }

    [Fact]
    public async Task TheOtherWindowLeavesTheWorktree_BeforeGitRemovesItsFolder()
    {
        other.Workspace.Focus(fixture.Linked);
        string? shownWhenGitRan = null;
        Kit.Worktrees.BeforeRemove = () => shownWhenGitRan = other.Workspace.Repo!.DisplayName;

        await Kit.WorktreeActions.RemoveAsync(Info(fixture.LinkedPath));

        Assert.Equal(MainName, shownWhenGitRan);
    }

    [Fact]
    public async Task AWindowOnAnotherWorktree_IsLeftAlone()
    {
        other.Workspace.Focus(fixture.Main);

        await Kit.WorktreeActions.RemoveAsync(Info(fixture.LinkedPath));

        Assert.Same(fixture.Main, other.Workspace.Repo);
    }

    [Fact]
    public async Task ADeclinedRemoval_LeavesEveryWindowWhereItWas()
    {
        other.Workspace.Focus(fixture.Linked);
        Kit.Dialogs.ConfirmResult = false;

        await Kit.WorktreeActions.RemoveAsync(Info(fixture.LinkedPath));

        Assert.Same(fixture.Linked, other.Workspace.Repo);
        Assert.Empty(Kit.Worktrees.Calls);
    }

    [Fact]
    public async Task AClosedWindow_IsNoLongerAskedToMove()
    {
        other.Workspace.Focus(fixture.Linked);
        other.WorktreeActions.Dispose();

        await Kit.WorktreeActions.RemoveAsync(Info(fixture.LinkedPath));

        Assert.Same(fixture.Linked, other.Workspace.Repo);
        Assert.Single(Kit.Worktrees.Calls);
    }

    [Fact]
    public async Task WhenAWindowCannotLeave_TheWorktreeIsNotRemoved()
    {
        Kit.FocusBroker.Register(new StuckWindow(fixture.LinkedPath));

        await Kit.WorktreeActions.RemoveAsync(Info(fixture.LinkedPath));

        Assert.Empty(Kit.Worktrees.Calls);
    }

    [Fact]
    public async Task MovingAWorktree_MakesEveryWindowThatShowsItFollowToTheNewFolder()
    {
        other.Workspace.Focus(fixture.Linked);
        var moved = Path.Combine(Path.GetTempPath(), "moved-worktree");
        Kit.Dialogs.FillCustom = content => ((WorktreeTextDialogViewModel)content).Text = moved;

        await Kit.WorktreeActions.MoveAsync(Info(fixture.LinkedPath));

        Assert.Equal("moved-worktree", other.Workspace.Repo!.DisplayName);
        Assert.Equal($"move {fixture.LinkedPath} {moved}", Assert.Single(Kit.Worktrees.Calls));
    }

    [Fact]
    public async Task Pruning_MovesEveryWindowWhoseFolderIsGone_ToTheMainWorktree()
    {
        other.Workspace.Focus(FakeWorkspace.MakeRepo("pruned-worktree-" + Guid.NewGuid().ToString("N")));
        Kit.Worktrees.PruneList.Add(fixture.MissingPath);

        await Kit.WorktreeActions.PruneAsync();

        Assert.Equal(MainName, other.Workspace.Repo!.DisplayName);
    }

    [Fact]
    public async Task Pruning_LeavesWindowsWhoseFolderStillExists()
    {
        other.Workspace.Focus(fixture.Linked);
        Kit.Worktrees.PruneList.Add(fixture.MissingPath);

        await Kit.WorktreeActions.PruneAsync();

        Assert.Same(fixture.Linked, other.Workspace.Repo);
    }

    [Fact]
    public async Task TheActingWindowStillLeavesItsOwnWorktreeFirst()
    {
        fixture.FocusLinked();
        TestAsync.Run(Kit.Monitor.RefreshAsync(true, CancellationToken.None));

        await Kit.WorktreeActions.RemoveAsync(Info(fixture.LinkedPath));

        Assert.Equal(MainName, Kit.Workspace.Repo!.DisplayName);
        Assert.Contains($"from={fixture.MainPath}", Assert.Single(Kit.Worktrees.Calls), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class StuckWindow : IWorktreeFocusFollower
    {
        public StuckWindow(string root)
        {
            FocusedWorktreeRoot = root;
        }

        public string? FocusedWorktreeRoot { get; }

        public Task<bool> MoveFocusAsync(string path) => Task.FromResult(false);
    }
}
