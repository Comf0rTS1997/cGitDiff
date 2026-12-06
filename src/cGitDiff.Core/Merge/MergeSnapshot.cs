using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Merge;

/// <summary>What a worktree looked like around one operation: its unfinished-operation state, HEAD and whether any path is unmerged.</summary>
public sealed record MergeSnapshot(RepoStateKind Kind, int Step, int Total, GitObjectId Head, bool HasUnmerged)
{
    public bool IsOperationInProgress => Kind is not RepoStateKind.None and not RepoStateKind.Bisect;

    /// <summary>True when this snapshot shows a stop the user must resolve that the earlier snapshot did not show.</summary>
    public bool StoppedSince(MergeSnapshot before)
    {
        bool newOperationState = IsOperationInProgress && (Kind != before.Kind || Step != before.Step || Total != before.Total);
        bool newConflicts = HasUnmerged && !before.HasUnmerged;
        return newOperationState || newConflicts;
    }
}
