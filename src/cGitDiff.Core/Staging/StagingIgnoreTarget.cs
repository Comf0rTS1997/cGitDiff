namespace cGitDiff.Core.Staging;

/// <summary>Which ignore file an ignore pattern is written to.</summary>
public enum StagingIgnoreTarget
{
    /// <summary>The .gitignore in the worktree folder, which is committed with the project.</summary>
    GitIgnore,

    /// <summary>The repository's private .git/info/exclude, which is never committed.</summary>
    InfoExclude,
}
