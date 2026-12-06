using System.IO;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Worktree;
using cGitDiff.Picker;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Worktree;

public sealed partial class WorktreeActions
{
    private const string UndoLabel = "Undo";

    /// <summary>Adds a removed worktree back at its folder on its branch, after checking that nothing has taken its place.</summary>
    public async Task UndoRemoveAsync(RepoWorktreeInfo removed)
    {
        if (await MainRepoAsync() is not { } main)
        {
            return;
        }

        if (WhyNotRestorable(removed) is { } reason)
        {
            toasts.Info(reason);
            return;
        }

        var result = await runner.RunWriteAsync($"Restore {removed.DisplayName}", false, token => worktrees.AddAsync(main, RestoreRequest(removed), token));
        if (result.IsSuccess)
        {
            toasts.Success($"Restored worktree {removed.DisplayName}.");
        }
    }

    private void ReportRemoval(RepoWorktreeInfo removed, bool force)
    {
        var text = $"Removed worktree {removed.DisplayName}.";
        if (force)
        {
            toasts.Success(text);
            return;
        }

        toasts.Show(ToastKind.Success, text, new ToastAction(UndoLabel, () => _ = PickerBackgroundWork.RunAsync(() => UndoRemoveAsync(removed), toasts)));
    }

    private static WorktreeAddRequest RestoreRequest(RepoWorktreeInfo removed)
    {
        return removed.IsDetached || removed.BranchName is null
            ? new WorktreeAddRequest(removed.Path, WorktreeBranchMode.Detached, null, removed.HeadId.ToString(), false, null)
            : new WorktreeAddRequest(removed.Path, WorktreeBranchMode.Existing, removed.BranchName, null, false, null);
    }

    private string? WhyNotRestorable(RepoWorktreeInfo removed)
    {
        if (Directory.Exists(removed.Path))
        {
            return $"The folder {removed.Path} exists again, so the worktree was not restored.";
        }

        if (removed.IsDetached || removed.BranchName is not { } branchName || refCache.Latest is not { } refs)
        {
            return null;
        }

        if (refs.Branches.FirstOrDefault(candidate => candidate.Name == branchName) is not { } branch)
        {
            return $"The branch {branchName} no longer exists, so the worktree was not restored.";
        }

        if (branch.WorktreePath is { } elsewhere && WorkspaceKeys.ForWorktree(elsewhere) != WorkspaceKeys.ForWorktree(removed.Path))
        {
            return $"The branch {branchName} is checked out in {elsewhere} now, so the worktree was not restored.";
        }

        return null;
    }
}
