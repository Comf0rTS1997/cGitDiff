using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>A local branch with its upstream tracking state and the worktree that has it checked out.</summary>
public sealed record LocalBranchInfo(
    string Name,
    GitObjectId Id,
    bool IsCurrent,
    string? Upstream,
    int Ahead,
    int Behind,
    bool UpstreamGone,
    string? WorktreePath,
    DateTimeOffset CommitterDate)
{
    public string FullName => RepoRefNames.LocalBranchPrefix + Name;

    public bool HasUpstream => Upstream is not null;
}

/// <summary>A remote-tracking branch; Name includes the remote, as in origin/main.</summary>
public sealed record RemoteBranchInfo(string Name, string Remote, GitObjectId Id, DateTimeOffset CommitterDate)
{
    public string FullName => RepoRefNames.RemoteBranchPrefix + Name;

    public string BranchName => Name[(Remote.Length + 1)..];
}

/// <summary>A tag; CommitId is the peeled commit, equal to Id for a lightweight tag.</summary>
public sealed record TagInfo(string Name, GitObjectId Id, GitObjectId CommitId, bool IsAnnotated, string Subject, DateTimeOffset Date)
{
    public string FullName => RepoRefNames.TagPrefix + Name;
}

/// <summary>Everything the pickers and the graph need to know about a repository's refs, from one for-each-ref call.</summary>
public sealed record RepoRefs(
    IReadOnlyList<LocalBranchInfo> Branches,
    IReadOnlyList<RemoteBranchInfo> RemoteBranches,
    IReadOnlyList<TagInfo> Tags,
    RepoHeadInfo Head,
    string? DefaultBranch)
{
    /// <summary>The branch name the repository's own git config names as the default (cgitdiff.defaultBranch); null means Auto.</summary>
    public string? ConfiguredDefaultBranch { get; init; }

    /// <summary>The full ref name Auto would pick whatever the setting says, for the settings box; null for a hand-made snapshot or when there is none.</summary>
    public string? AutoDefaultBranch { get; init; }

    /// <summary>What the setting says, what is in effect and whether the configured branch is gone.</summary>
    public RepoDefaultBranchChoice DefaultBranchChoice => RepoDefaultBranch.ChoiceOf(this);
}

/// <summary>Ref name prefixes shared by the ref readers.</summary>
public static class RepoRefNames
{
    public const string LocalBranchPrefix = "refs/heads/";
    public const string RemoteBranchPrefix = "refs/remotes/";
    public const string TagPrefix = "refs/tags/";
}
