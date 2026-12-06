using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Menus;

/// <summary>The kind of ref a menu was opened on.</summary>
public enum MenuRefKind
{
    LocalBranch,
    RemoteBranch,
    Tag,
}

/// <summary>What a ref menu was opened on; Name is the short name, as in feature/x, origin/main or v1.0.</summary>
public sealed record MenuRefContext(RepoContext Repo, MenuRefKind Kind, string Name, GitObjectId CommitId)
{
    public string FullName => Kind switch
    {
        MenuRefKind.LocalBranch => RepoRefNames.LocalBranchPrefix + Name,
        MenuRefKind.RemoteBranch => RepoRefNames.RemoteBranchPrefix + Name,
        _ => RepoRefNames.TagPrefix + Name,
    };
}
