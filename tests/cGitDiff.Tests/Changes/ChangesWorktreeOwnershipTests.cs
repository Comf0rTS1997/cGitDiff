using cGitDiff.Changes;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Changes;

/// <summary>The workspace moves its focus before the old page is released, so a page must save under the worktree it was opened on.</summary>
public sealed class ChangesWorktreeOwnershipTests : IDisposable
{
    private const string OtherWorktree = "changes-other-worktree";

    private readonly ChangesTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public async Task Leaving_for_another_worktree_saves_the_draft_under_the_old_worktree_and_leaves_the_new_one_alone()
    {
        string? keyA = host.State.CurrentKey;
        ChangesViewModel pageA = host.CreateViewModel();
        await pageA.ActivateAsync(null, CancellationToken.None);
        pageA.Commit.Summary = "Draft written in A";
        pageA.Commit.SignOff = true;

        host.Workspace.Focus(FakeWorkspace.MakeRepo(OtherWorktree));
        string? keyB = host.State.CurrentKey;
        host.State.UpdateView(keyB, view => view with { Summary = "Draft that belongs to B", NoVerify = true });
        pageA.Deactivate();

        ChangesViewState savedA = host.State.ViewOf(keyA);
        ChangesViewState savedB = host.State.ViewOf(keyB);
        Assert.NotEqual(keyA, keyB);
        Assert.Equal("Draft written in A", savedA.Summary);
        Assert.True(savedA.SignOff);
        Assert.False(savedA.NoVerify);
        Assert.Equal("Draft that belongs to B", savedB.Summary);
        Assert.True(savedB.NoVerify);
        Assert.False(savedB.SignOff);
    }

    [Fact]
    public async Task Closing_the_repository_still_keeps_the_draft_of_the_worktree_that_was_open()
    {
        string? key = host.State.CurrentKey;
        ChangesViewModel page = host.CreateViewModel();
        await page.ActivateAsync(null, CancellationToken.None);
        page.Commit.Summary = "Kept after close";

        host.Workspace.Close();
        page.Deactivate();

        Assert.Equal("Kept after close", host.State.ViewOf(key).Summary);
    }

    [Fact]
    public async Task The_list_width_is_saved_under_the_worktree_the_page_belongs_to()
    {
        string? keyA = host.State.CurrentKey;
        ChangesViewModel pageA = host.CreateViewModel();
        await pageA.ActivateAsync(null, CancellationToken.None);
        pageA.SaveListWidth(377);

        host.Workspace.Focus(FakeWorkspace.MakeRepo(OtherWorktree));
        pageA.SaveListWidth(388);
        pageA.Deactivate();

        Assert.Equal(388, host.State.ViewOf(keyA).ListWidth);
        Assert.Equal(0, host.State.ViewOf(host.State.CurrentKey).ListWidth);
    }

    [Fact]
    public async Task A_commit_made_after_the_focus_moved_still_clears_the_draft_of_its_own_worktree()
    {
        string? keyA = host.State.CurrentKey;
        host.Status.Status = ChangesEntries.Status("feature/x", ChangesEntries.Staged("s.txt"));
        ChangesViewModel pageA = host.CreateViewModel();
        await pageA.ActivateAsync(null, CancellationToken.None);
        pageA.Commit.Summary = "About to commit";
        pageA.Commit.SaveDraft();
        host.Workspace.Focus(FakeWorkspace.MakeRepo(OtherWorktree));
        host.State.UpdateView(host.State.CurrentKey, view => view with { Summary = "B stays" });

        await pageA.Commit.CommitCommand.ExecuteAsync(null);

        Assert.Equal(string.Empty, host.State.ViewOf(keyA).Summary);
        Assert.Equal("B stays", host.State.ViewOf(host.State.CurrentKey).Summary);
    }

    [Fact]
    public async Task A_page_ignores_repository_events_of_the_worktree_that_replaced_its_own()
    {
        ChangesViewModel pageA = host.CreateViewModel();
        await pageA.ActivateAsync(null, CancellationToken.None);
        int calls = host.Status.Calls;

        host.Workspace.Focus(FakeWorkspace.MakeRepo(OtherWorktree));
        host.Workspace.RequestRefresh(cGitDiff.Core.Repo.RepoChangeFlags.WorkingTree);
        await Task.Delay(100);

        Assert.Equal(calls, host.Status.Calls);
    }
}
