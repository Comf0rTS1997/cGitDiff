using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>One entry of `git worktree list`.</summary>
public sealed record RepoWorktreeInfo(
    string Path,
    GitObjectId HeadId,
    string? BranchRef,
    bool IsDetached,
    bool IsBare,
    bool IsLocked,
    string? LockReason,
    bool IsPrunable,
    string? PrunableReason,
    bool IsMain,
    bool FolderExists)
{
    public string? BranchName => BranchRef is { } name && name.StartsWith(RepoRefNames.LocalBranchPrefix, StringComparison.Ordinal)
        ? name[RepoRefNames.LocalBranchPrefix.Length..]
        : BranchRef;

    public string DisplayName => System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(Path));
}
