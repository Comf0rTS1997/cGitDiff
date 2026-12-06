using System.Windows;
using cGitDiff.Workspace;

namespace cGitDiff.Windowing;

/// <summary>The window service as one window scope sees it: windows it opens belong to the worktree that scope shows, so they share its state and not a blank one.</summary>
public sealed class WindowingScopedService : IWindowingService
{
    private readonly WindowingService inner;
    private readonly IWorkspace workspace;

    public WindowingScopedService(WindowingService inner, IWorkspace workspace)
    {
        this.inner = inner;
        this.workspace = workspace;
    }

    public Task<bool> OpenShellAsync(string path)
    {
        return inner.OpenShellAsync(path);
    }

    public Task<bool> FocusWorktreeAsync(IWorkspace requester, string path)
    {
        return inner.FocusWorktreeAsync(requester, path);
    }

    public void ShowShellOrActivate()
    {
        inner.ShowShellOrActivate();
    }

    public void ShowSettings()
    {
        inner.ShowSettings();
    }

    public void ShowAbout()
    {
        inner.ShowAbout();
    }

    public bool TryActivate(string key)
    {
        return inner.TryActivate(key);
    }

    public TWindow OpenOrActivate<TWindow>(string key)
        where TWindow : Window
    {
        return inner.OpenSecondary<TWindow>(workspace.Repo, key, (_, _) =>
        {
        });
    }

    public TWindow OpenOrActivate<TWindow>(string key, Action<TWindow, IServiceProvider> initialize)
        where TWindow : Window
    {
        return inner.OpenSecondary(workspace.Repo, key, initialize);
    }
}
