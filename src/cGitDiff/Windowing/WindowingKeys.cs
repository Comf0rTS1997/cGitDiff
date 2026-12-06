using cGitDiff.Core.Repo;
using cGitDiff.Workspace;

namespace cGitDiff.Windowing;

/// <summary>The keys under which windows are opened or brought forward; asking again for an open key activates its window.</summary>
public static class WindowingKeys
{
    public const string ShellPrefix = "Shell:";

    public const string ComparePrefix = "Compare:";

    public const string RepoSettingsPrefix = "RepoSettings:";

    public const string CommitPrefix = "Commit:";

    private const string CommitSeparator = "|";

    public static string Shell(string worktreePath)
    {
        return ShellPrefix + WorkspaceKeys.ForWorktree(worktreePath);
    }

    public static string Compare(string pairKey)
    {
        return ComparePrefix + pairKey;
    }

    public static string RepoSettingsFor(string commonDir)
    {
        return RepoSettingsPrefix + WorkspaceKeys.ForWorktree(commonDir);
    }

    public static string Commit(string sha)
    {
        return CommitPrefix + sha;
    }

    /// <summary>The key of a commit or comparison window of one worktree, so the same commit opened from another worktree gets a window of its own.</summary>
    public static string Commit(RepoContext repo, string commitOrPair)
    {
        return CommitPrefix + WorkspaceKeys.ForWorktree(repo.WorktreeRoot) + CommitSeparator + commitOrPair;
    }
}
