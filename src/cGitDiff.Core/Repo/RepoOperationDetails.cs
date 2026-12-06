namespace cGitDiff.Core.Repo;

/// <summary>What the bar of an unfinished merge, rebase, cherry-pick or revert says about it; a piece git does not hold is null.</summary>
public sealed record RepoOperationDetails(
    string? RebaseBranch,
    RepoOperationCommit? RebaseOnto,
    RepoOperationCommit? StoppedCommit,
    string? MergeHeadName,
    RepoOperationCommit? MergeHead)
{
    /// <summary>Nothing is in progress, or git holds none of the pieces.</summary>
    public static RepoOperationDetails None { get; } = new(null, null, null, null, null);
}
