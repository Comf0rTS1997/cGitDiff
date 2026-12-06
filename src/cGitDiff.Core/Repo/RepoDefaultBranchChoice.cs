namespace cGitDiff.Core.Repo;

/// <summary>The default branch setting of a repository: the configured name (null for Auto), the full ref name in effect, and whether the configured branch is gone so Auto is in effect instead.</summary>
public sealed record RepoDefaultBranchChoice(string? Configured, string? Effective, bool IsStale)
{
    public bool IsAuto => Configured is null;

    /// <summary>The short name of the branch in effect, or null when there is none.</summary>
    public string? EffectiveName => Effective is null ? null : RepoDefaultBranch.ShortNameOf(Effective);
}
