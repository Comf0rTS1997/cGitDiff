namespace cGitDiff.Shell;

/// <summary>Keeps one snapshot of the focused worktree up to date and says when it changed.</summary>
public interface IShellRepoMonitor
{
    /// <summary>Raised on the UI thread after Current was replaced.</summary>
    event EventHandler? Changed;

    ShellRepoSnapshot Current { get; }
}
