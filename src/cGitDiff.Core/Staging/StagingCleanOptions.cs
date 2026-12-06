namespace cGitDiff.Core.Staging;

/// <summary>What `git clean` is allowed to remove.</summary>
public sealed record StagingCleanOptions(bool IncludeDirectories, bool IncludeIgnored);
