using cGitDiff.Core.Branch;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Safety;
using cGitDiff.Toasts;

namespace cGitDiff.Branch;

public sealed partial class BranchActions
{
    private const string DeleteConfirm = "Delete";
    private const string DeleteAnywayConfirm = "Delete anyway (-D)";

    private enum DeleteOutcome
    {
        Deleted,
        NotFullyMerged,
    }

    /// <summary>Deletes a local branch; when git refuses because it holds unmerged commits, offers the forced delete as a danger step.</summary>
    public async Task DeleteAsync(string name)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var consequence = $"The branch {name} is removed. Its commits stay reachable from other branches or the reflog.";
        var request = new DangerDialogRequest($"Delete branch {name}?", consequence, DeleteConfirm, CancelText);
        if (!await safety.ConfirmDestructiveAsync(SafetyAction.DeleteBranch, request))
        {
            return;
        }

        var result = await runner.RunAsync(new OperationRequest<DeleteOutcome>($"Delete {name}", (_, token) => TryDeleteAsync(repo, name, token), RepoChangeFlags.Refs));
        if (!result.IsSuccess)
        {
            return;
        }

        if (result.Value == DeleteOutcome.NotFullyMerged)
        {
            await DeleteUnmergedAsync(repo, name);
            return;
        }

        toasts.Success($"Deleted {name}.");
    }

    /// <summary>Deletes a branch on the server after a danger confirmation that the delete-on-server toggle can turn off.</summary>
    public async Task DeleteRemoteAsync(string remoteBranch)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var refs = refCache.Latest;
        var remote = RemoteOf(remoteBranch, refs);
        var branch = LocalNameOf(remoteBranch, refs);
        var consequence = $"{branch} is deleted on {remote}. Teammates who track it keep their local copies.";
        var request = new DangerDialogRequest($"Delete {remoteBranch} on the server?", consequence, "Delete remote branch", CancelText);
        if (!await safety.ConfirmDestructiveAsync(SafetyAction.DeleteRemoteRef, request))
        {
            return;
        }

        var result = await runner.RunWriteAsync($"Delete {remoteBranch}", false, token => branches.DeleteRemoteAsync(repo, remote, branch, token));
        if (result.IsSuccess)
        {
            toasts.Success($"Deleted {remoteBranch}.");
        }
    }

    private async Task<DeleteOutcome> TryDeleteAsync(RepoContext repo, string name, CancellationToken cancellationToken)
    {
        try
        {
            await branches.DeleteAsync(repo, name, false, cancellationToken);
            return DeleteOutcome.Deleted;
        }
        catch (GitError error) when (BranchDeleteFailure.IsNotFullyMerged(error))
        {
            return DeleteOutcome.NotFullyMerged;
        }
    }

    private async Task DeleteUnmergedAsync(RepoContext repo, string name)
    {
        var consequence = $"{name} has commits that no other branch has. Deleting it can lose that work.";
        if (!await dialogs.ConfirmDangerAsync(new DangerDialogRequest("Branch is not fully merged", consequence, DeleteAnywayConfirm, CancelText)))
        {
            return;
        }

        var result = await runner.RunWriteAsync($"Delete {name}", false, token => branches.DeleteAsync(repo, name, true, token));
        if (result.IsSuccess)
        {
            toasts.Success($"Deleted {name}.");
        }
    }
}
