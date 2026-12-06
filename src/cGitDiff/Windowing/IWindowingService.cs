using System.Windows;
using cGitDiff.Workspace;

namespace cGitDiff.Windowing;

/// <summary>Opens the windows of the one cGitDiff process: shell windows per worktree and keyed secondary windows.</summary>
public interface IWindowingService
{
    /// <summary>Opens a shell window on the worktree of the path, or brings its window forward; a failure is shown to the user and returns false.</summary>
    Task<bool> OpenShellAsync(string path);

    /// <summary>Switches the requesting window to the worktree, or brings forward the window that already has it.</summary>
    Task<bool> FocusWorktreeAsync(IWorkspace requester, string path);

    /// <summary>Brings a shell window forward, or opens one on the welcome page when none is open.</summary>
    void ShowShellOrActivate();

    void ShowSettings();

    void ShowAbout();

    /// <summary>Brings forward the window of the key when it is open; keys follow WindowKeys.</summary>
    bool TryActivate(string key);

    /// <summary>Opens a window of its own DI scope under the key, or brings the open one forward.</summary>
    TWindow OpenOrActivate<TWindow>(string key)
        where TWindow : Window;

    /// <summary>As above; initialize runs only when the window is new, before it is shown.</summary>
    TWindow OpenOrActivate<TWindow>(string key, Action<TWindow, IServiceProvider> initialize)
        where TWindow : Window;
}
