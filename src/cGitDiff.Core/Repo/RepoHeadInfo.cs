using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>Where HEAD points: a branch (BranchName set) or a detached commit; Id is empty on an unborn branch.</summary>
public sealed record RepoHeadInfo(string? BranchName, GitObjectId Id)
{
    public bool IsDetached => BranchName is null;
}
