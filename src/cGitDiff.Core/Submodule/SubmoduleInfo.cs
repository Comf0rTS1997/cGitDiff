using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Submodule;

/// <summary>One submodule of the superproject; RelativePath uses forward slashes and Id is the commit the superproject records.</summary>
public sealed record SubmoduleInfo(string Name, string RelativePath, string? Url, GitObjectId Id, SubmoduleState State)
{
    public bool IsInitialized => State != SubmoduleState.NotInitialized;

    /// <summary>The folder of the submodule, which is also the worktree path to switch to when opening it.</summary>
    public string FullPathIn(RepoContext repo)
    {
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(repo.WorktreeRoot, RelativePath));
    }
}
