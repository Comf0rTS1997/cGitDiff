namespace cGitDiff.Core.Repo;

/// <summary>The multi-step operation a worktree is stopped in the middle of.</summary>
public enum RepoStateKind
{
    None,
    Merge,
    Rebase,
    CherryPick,
    Revert,
    Am,
    Bisect,
}
