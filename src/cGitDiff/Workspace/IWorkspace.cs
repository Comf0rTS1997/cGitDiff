using cGitDiff.Core.Repo;

namespace cGitDiff.Workspace;

/// <summary>The repository and worktree one shell window is focused on; each window has its own.</summary>
public interface IWorkspace
{
    /// <summary>The focused worktree, or null while the welcome page is showing.</summary>
    RepoContext? Repo { get; }

    /// <summary>The key of the focused worktree for per-worktree state, or null without a repository.</summary>
    string? WorktreeKey { get; }

    /// <summary>Raised on the UI thread after the focused worktree changed, including to none.</summary>
    event EventHandler? FocusChanged;

    /// <summary>Raised on the UI thread after the watcher saw changes, or after a refresh was requested; already debounced.</summary>
    event EventHandler<RepoChangedEventArgs>? RepositoryChanged;

    /// <summary>Focuses the worktree at the path; throws GitError with a plain message when it is not a repository.</summary>
    Task SwitchToAsync(string path, CancellationToken cancellationToken);

    /// <summary>Drops the focus, which returns the window to the welcome page.</summary>
    void Close();

    /// <summary>Asks for RepositoryChanged with these flags, through the same debounce as file changes.</summary>
    void RequestRefresh(RepoChangeFlags flags);
}
