using System.IO;

namespace cGitDiff.Workspace;

/// <summary>Builds the keys under which per-worktree state is stored.</summary>
public static class WorkspaceKeys
{
    /// <summary>The same worktree gives the same key whatever the casing or trailing separator of the path.</summary>
    public static string ForWorktree(string worktreePath)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(worktreePath)).ToLowerInvariant();
    }
}
