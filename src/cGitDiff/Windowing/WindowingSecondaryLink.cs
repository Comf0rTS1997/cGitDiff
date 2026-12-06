using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Windowing;

/// <summary>Ties a secondary window to the worktree it shows: its workspace is focused on it, its bisect mode follows it, and navigation from the window happens in the shell window that shows it.</summary>
public sealed class WindowingSecondaryLink
{
    private const string NoShellText = "The window of this repository is closed, so there is no page to show it in.";

    private readonly IWorkspace workspace;
    private readonly IWorkspaceNavigator navigator;
    private readonly WindowingService windows;
    private readonly AppModeWorktreeFollower follower;
    private readonly IToastService toasts;

    public WindowingSecondaryLink(IWorkspace workspace, IWorkspaceNavigator navigator, WindowingService windows, AppModeWorktreeFollower follower, IToastService toasts)
    {
        this.workspace = workspace;
        this.navigator = navigator;
        this.windows = windows;
        this.follower = follower;
        this.toasts = toasts;
    }

    /// <summary>Call on the new scope before the window is made, so everything the window builds already sees the repository, the mode and the routing.</summary>
    public void Attach(RepoContext repo)
    {
        follower.Follow(repo);

        // The route comes first, or the focus change below would make the navigator restore a page of its own.
        if (navigator is WorkspaceNavigator routable)
        {
            routable.RouteTo((key, parameter) => NavigateInShellAsync(repo, key, parameter));
        }

        if (workspace is WorkspaceFocus focus)
        {
            focus.FocusOn(repo);
        }
    }

    private async Task NavigateInShellAsync(RepoContext repo, WorkspacePageKey key, object? parameter)
    {
        var shell = windows.ActivateShellOf(repo);
        if (shell is null)
        {
            toasts.Info(NoShellText);
            return;
        }

        await shell.NavigateAsync(key, parameter);
    }
}
