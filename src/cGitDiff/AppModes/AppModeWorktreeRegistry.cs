using System.Collections.Concurrent;
using cGitDiff.Core.Repo;
using cGitDiff.Workspace;

namespace cGitDiff.AppModes;

/// <summary>The mode each worktree is in, shared by every window of the process, so a secondary window follows the worktree it shows and not the shell window that opened it.</summary>
public sealed class AppModeWorktreeRegistry
{
    private readonly ConcurrentDictionary<string, AppMode> modes = new(StringComparer.Ordinal);

    /// <summary>Raised with the worktree key after that worktree changed mode.</summary>
    public event EventHandler<string>? Changed;

    public static string KeyOf(RepoContext repo)
    {
        return WorkspaceKeys.ForWorktree(repo.WorktreeRoot);
    }

    public AppMode ModeOf(RepoContext repo)
    {
        return modes.GetValueOrDefault(KeyOf(repo), AppMode.Normal);
    }

    public void Publish(RepoContext repo, AppMode mode)
    {
        var key = KeyOf(repo);
        var current = modes.GetValueOrDefault(key, AppMode.Normal);
        if (current == mode)
        {
            return;
        }

        modes[key] = mode;
        Changed?.Invoke(this, key);
    }
}
