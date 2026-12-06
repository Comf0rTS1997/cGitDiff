using System.IO;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Dialogs;
using cGitDiff.Picker;
using cGitDiff.Toasts;

namespace cGitDiff.Worktree;

public sealed partial class WorktreeActions
{
    private const string RemoveTitle = "Remove worktree?";
    private const string DirtyTitle = "Worktree has uncommitted work";
    private const string ForceConfirm = "Remove anyway (--force)";

    /// <summary>Removes a worktree after the confirmation its state calls for; the window leaves it for the main worktree first.</summary>
    public async Task RemoveAsync(RepoWorktreeInfo worktree)
    {
        var dirty = await ReadDirtyFilesAsync(worktree);
        if (dirty is null)
        {
            return;
        }

        var plan = WorktreeRemovePlanner.Plan(worktree, dirty);
        if (!await ConfirmRemovalAsync(worktree, plan))
        {
            return;
        }

        if (await MainRepoAsync() is not { } main || !await focusBroker.MoveFocusAsync(worktree.Path, main.WorktreeRoot))
        {
            return;
        }

        var force = plan.Step == WorktreeRemoveStep.ConfirmDirty;
        var result = await runner.RunWriteAsync($"Remove {worktree.DisplayName}", false, token => worktrees.RemoveAsync(main, worktree.Path, force, token));
        if (!result.IsSuccess)
        {
            return;
        }

        ReportRemoval(worktree, force);
    }

    /// <summary>Lists stale worktree records, asks, then prunes them; the window moves to the main worktree if its own folder is gone.</summary>
    public async Task PruneAsync()
    {
        if (await MainRepoAsync() is not { } main)
        {
            return;
        }

        var preview = await runner.RunReadAsync("Check stale worktrees", token => worktrees.PruneAsync(main, true, token));
        if (!preview.IsSuccess)
        {
            return;
        }

        if (preview.Value!.Count == 0)
        {
            toasts.Info("No stale worktrees.");
            return;
        }

        var request = new DangerDialogRequest("Prune stale worktrees?", "These worktrees point to folders that no longer exist. Pruning frees their branches for checkout elsewhere.", "Prune", CancelText) { Items = preview.Value };
        if (!await dialogs.ConfirmDangerAsync(request))
        {
            return;
        }

        var result = await runner.RunWriteAsync("Prune worktrees", false, token => worktrees.PruneAsync(main, false, token));
        if (result.IsSuccess)
        {
            toasts.Success($"Pruned {preview.Value.Count} stale worktree(s).");
            await focusBroker.MoveMissingFocusAsync(main.WorktreeRoot);
        }
    }

    private async Task<IReadOnlyList<string>?> ReadDirtyFilesAsync(RepoWorktreeInfo worktree)
    {
        if (worktree.IsMain || worktree.IsLocked || !worktree.FolderExists)
        {
            return [];
        }

        var result = await runner.RunReadAsync($"Check {worktree.DisplayName}", token => ListChangedFilesAsync(worktree.Path, token));
        return result.IsSuccess ? result.Value : null;
    }

    private async Task<IReadOnlyList<string>> ListChangedFilesAsync(string path, CancellationToken cancellationToken)
    {
        var context = await locator.OpenAsync(path, cancellationToken);
        var result = await status.GetStatusAsync(context, StatusUntrackedMode.All, cancellationToken);
        return result.Entries.Select(entry => entry.Path).ToList();
    }

    private async Task<bool> ConfirmRemovalAsync(RepoWorktreeInfo worktree, WorktreeRemovePlan plan)
    {
        switch (plan.Step)
        {
            case WorktreeRemoveStep.RefuseMain:
                toasts.Warning("The main worktree cannot be removed.");
                return false;
            case WorktreeRemoveStep.UnlockFirst:
                toasts.Warning($"{worktree.DisplayName} is locked. Unlock it before removing it.");
                return false;
            case WorktreeRemoveStep.ConfirmDirty:
                var danger = new DangerDialogRequest(DirtyTitle, $"{worktree.DisplayName} has changes that exist nowhere else. Removing it deletes them. This cannot be undone.", ForceConfirm, CancelText) { Items = plan.DirtyFiles };
                return await dialogs.ConfirmDangerAsync(danger);
            default:
                var message = $"Deletes the folder {worktree.Path} and its administrative files. The branch and its commits stay in the repository.";
                return await dialogs.ConfirmAsync(new ConfirmDialogRequest(RemoveTitle, message, "Remove", CancelText));
        }
    }
}
