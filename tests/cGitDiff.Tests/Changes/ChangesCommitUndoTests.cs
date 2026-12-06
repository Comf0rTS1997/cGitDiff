using cGitDiff.Changes;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Reflog;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Changes;

/// <summary>The Undo of the commit toast over real git: it undoes the commit while it is the last operation and says why not once it is not.</summary>
public sealed class ChangesCommitUndoTests : IDisposable
{
    private readonly ReflogTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public async Task Undo_moves_the_branch_back_while_the_commit_is_still_the_last_operation()
    {
        var first = host.Repo.CommitFile("a.txt", "one\n", "first");
        var second = host.Repo.CommitFile("a.txt", "two\n", "second");
        RepoContext repo = await host.OpenAsync();

        await Create().UndoAsync(repo, second);

        Assert.Equal(first, host.Repo.Head);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Success && toast.Text.StartsWith("Undone:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Undo_refuses_when_another_commit_has_been_made_since_and_changes_nothing()
    {
        var first = host.Repo.CommitFile("a.txt", "one\n", "first");
        var second = host.Repo.CommitFile("a.txt", "two\n", "second");
        RepoContext repo = await host.OpenAsync();
        var third = host.Repo.CommitFile("a.txt", "three\n", "third");

        await Create().UndoAsync(repo, second);

        Assert.Equal(third, host.Repo.Head);
        Assert.NotEqual(first, host.Repo.Head);
        Assert.Empty(host.Dialogs.Confirms);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Info && toast.Text.StartsWith("HEAD has moved on from", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Undo_refuses_when_another_repository_has_been_opened_since()
    {
        host.Repo.CommitFile("a.txt", "one\n", "first");
        var second = host.Repo.CommitFile("a.txt", "two\n", "second");
        RepoContext repo = await host.OpenAsync();
        host.Workspace.Focus(FakeWorkspace.MakeRepo("another"));

        await Create().UndoAsync(repo, second);

        Assert.Equal(second, host.Repo.Head);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Info && toast.Text.StartsWith("Another repository is open now", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_toast_action_is_labelled_Undo()
    {
        host.Repo.CommitFile("a.txt", "one\n", "first");
        var second = host.Repo.CommitFile("a.txt", "two\n", "second");
        RepoContext repo = await host.OpenAsync();

        ToastAction action = Create().ActionFor(repo, second);

        Assert.Equal("Undo", action.Label);
    }

    private ChangesCommitUndo Create()
    {
        return new ChangesCommitUndo(host.Workspace, new RepoStateReader(host.Ops.Context.Clients), host.Refs, host.Ops.Undo, host.Undo, host.Toasts);
    }
}
