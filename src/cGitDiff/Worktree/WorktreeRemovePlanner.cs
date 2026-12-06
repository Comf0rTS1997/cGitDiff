using cGitDiff.Core.Repo;

namespace cGitDiff.Worktree;

/// <summary>What removing a worktree must do first.</summary>
public enum WorktreeRemoveStep
{
    RefuseMain,
    UnlockFirst,
    ConfirmClean,
    ConfirmDirty,
}

/// <summary>The decision for one removal; DirtyFiles is filled only when the worktree has uncommitted or untracked files.</summary>
public sealed record WorktreeRemovePlan(WorktreeRemoveStep Step, IReadOnlyList<string> DirtyFiles);

/// <summary>Decides how a worktree may be removed: never the main one, a locked one only after unlocking, a dirty one only with force.</summary>
public static class WorktreeRemovePlanner
{
    public static WorktreeRemovePlan Plan(RepoWorktreeInfo worktree, IReadOnlyList<string> dirtyFiles)
    {
        if (worktree.IsMain)
        {
            return new WorktreeRemovePlan(WorktreeRemoveStep.RefuseMain, []);
        }

        if (worktree.IsLocked)
        {
            return new WorktreeRemovePlan(WorktreeRemoveStep.UnlockFirst, []);
        }

        return dirtyFiles.Count > 0
            ? new WorktreeRemovePlan(WorktreeRemoveStep.ConfirmDirty, dirtyFiles)
            : new WorktreeRemovePlan(WorktreeRemoveStep.ConfirmClean, []);
    }
}
