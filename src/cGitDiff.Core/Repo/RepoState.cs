using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>What a worktree is in the middle of, read from its git dir without calling git.</summary>
public sealed record RepoState(
    RepoStateKind Kind,
    bool IsBisecting,
    int Step,
    int Total,
    RepoHeadInfo Head,
    string? RebaseHeadName,
    GitObjectId RebaseOnto)
{
    public bool IsInProgress => Kind is not RepoStateKind.None and not RepoStateKind.Bisect;

    public bool IsDetachedHead => Head.IsDetached;
}
