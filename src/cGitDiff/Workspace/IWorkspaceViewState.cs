namespace cGitDiff.Workspace;

/// <summary>Per-worktree state that survives switching worktrees and restarting; each feature keeps its own record type, so features never share a state.</summary>
public interface IWorkspaceViewState
{
    /// <summary>The record of type T saved for the worktree, or a new default one.</summary>
    T Get<T>(string worktreeKey)
        where T : class, new();

    /// <summary>Replaces the record of type T for the worktree with the result of the change and saves it with the settings.</summary>
    void Update<T>(string worktreeKey, Func<T, T> change)
        where T : class, new();
}
