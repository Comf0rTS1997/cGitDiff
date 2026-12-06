using System.Windows;
using cGitDiff.About;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Workspace;
using cGitDiff.Worktree;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Windowing;

/// <summary>Creates each window in its own DI scope and disposes the scope when the window closes; windows of a worktree share that worktree's state.</summary>
public sealed class WindowingService : IWindowingService
{
    private const string OpenFailedTitle = "Could not open the repository";

    private readonly IServiceProvider services;
    private readonly RepoLocator locator;
    private readonly WindowingPlacementKeeper placement;
    private readonly Action<Window> show;
    private readonly SemaphoreSlim opens = new(1, 1);
    private readonly List<WindowingShellEntry> shells = [];
    private readonly Dictionary<string, Window> keyed = new(StringComparer.OrdinalIgnoreCase);
    private WindowingShellEntry? lastShell;

    public WindowingService(IServiceProvider services, RepoLocator locator, WindowingPlacementKeeper placement)
        : this(services, locator, placement, window => window.Show())
    {
    }

    /// <summary>Lets a test stand in for showing a window.</summary>
    internal WindowingService(IServiceProvider services, RepoLocator locator, WindowingPlacementKeeper placement, Action<Window> show)
    {
        this.services = services;
        this.locator = locator;
        this.placement = placement;
        this.show = show;
    }

    public Task<bool> OpenShellAsync(string path)
    {
        return OpenInShellAsync(path, () => FindEmptyShell() ?? CreateShell());
    }

    /// <summary>Opens a path another process forwarded in the window used last, or in a new window when that one is bisecting and must keep its repository.</summary>
    public Task<bool> OpenInRunningWindowAsync(string path)
    {
        return OpenInShellAsync(path, () => FindEmptyShell() ?? SwitchableLastShell() ?? CreateShell());
    }

    public Task<bool> FocusWorktreeAsync(IWorkspace requester, string path)
    {
        return OpenOneAtATimeAsync(path, async repo =>
        {
            if (!TryActivateShell(repo.WorktreeRoot))
            {
                await requester.SwitchToAsync(repo.WorktreeRoot, CancellationToken.None);
            }
        });
    }

    /// <summary>The shell windows now open, for tests.</summary>
    internal IReadOnlyList<WindowingShellEntry> Shells => shells;

    /// <summary>Brings forward the shell window that shows the worktree and returns its navigator; null when no shell window has it.</summary>
    public IWorkspaceNavigator? ActivateShellOf(RepoContext repo)
    {
        var entry = FindShell(WorkspaceKeys.ForWorktree(repo.WorktreeRoot));
        if (entry is null)
        {
            return null;
        }

        Present(entry.Window);
        return entry.ViewModel.Navigator;
    }

    public void ShowShellOrActivate()
    {
        if (shells.Count > 0)
        {
            Present(shells[^1].Window);
            return;
        }

        var entry = CreateShell();
        _ = entry.ViewModel.StartAsync();
        Present(entry.Window);
    }

    public void ShowSettings()
    {
        var shell = shells.FirstOrDefault(entry => entry.Window.IsActive) ?? shells.LastOrDefault();
        if (shell is null)
        {
            return;
        }

        _ = services.GetRequiredService<SettingsDialogLauncher>().ShowAsync(shell.Dialogs);
    }

    public void ShowAbout()
    {
        var shell = shells.FirstOrDefault(entry => entry.Window.IsActive) ?? shells.LastOrDefault();
        if (shell is null)
        {
            return;
        }

        _ = services.GetRequiredService<AboutDialogLauncher>().ShowAsync(shell.Dialogs);
    }

    public bool TryActivate(string key)
    {
        if (key.StartsWith(WindowingKeys.ShellPrefix, StringComparison.Ordinal))
        {
            return TryActivateShell(key[WindowingKeys.ShellPrefix.Length..]);
        }

        if (!keyed.TryGetValue(key, out var window))
        {
            return false;
        }

        Present(window);
        return true;
    }

    public TWindow OpenOrActivate<TWindow>(string key)
        where TWindow : Window
    {
        return OpenSecondary<TWindow>(null, key, (_, _) =>
        {
        });
    }

    public TWindow OpenOrActivate<TWindow>(string key, Action<TWindow, IServiceProvider> initialize)
        where TWindow : Window
    {
        return OpenSecondary(null, key, initialize);
    }

    /// <summary>Opens a window in a scope of its own that shares the state of the worktree, or brings the open one forward; a null repo means a window of no worktree, such as Settings.</summary>
    public TWindow OpenSecondary<TWindow>(RepoContext? repo, string key, Action<TWindow, IServiceProvider> initialize)
        where TWindow : Window
    {
        if (keyed.TryGetValue(key, out var existing))
        {
            Present(existing);
            return (TWindow)existing;
        }

        var scope = services.CreateScope();
        try
        {
            // The link comes first, so the window and its view models are built over the shared workspace, mode and navigator.
            if (repo is not null)
            {
                scope.ServiceProvider.GetRequiredService<WindowingSecondaryLink>().Attach(repo);
            }

            var window = scope.ServiceProvider.GetRequiredService<TWindow>();
            initialize(window, scope.ServiceProvider);
            Register(window, scope, key);
            CloseWhenFocusLeaves(window, scope.ServiceProvider, repo);
            Present(window);
            return window;
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    private void Register(Window window, IServiceScope scope, string key)
    {
        placement.Attach(window, keyed.Values.Count(sibling => sibling.GetType() == window.GetType()));
        keyed[key] = window;
        window.Closed += (_, _) =>
        {
            keyed.Remove(key);
            scope.Dispose();
        };
    }

    // Whoever moves or removes the worktree retargets its workspaces; a window that was bound to it has nothing left to show then.
    private void CloseWhenFocusLeaves(Window window, IServiceProvider scope, RepoContext? repo)
    {
        if (repo is null)
        {
            return;
        }

        var workspace = scope.GetRequiredService<IWorkspace>();
        void OnFocusChanged(object? sender, EventArgs e)
        {
            if (!repo.Equals(workspace.Repo))
            {
                window.Close();
            }
        }

        workspace.FocusChanged += OnFocusChanged;
        window.Closed += (_, _) => workspace.FocusChanged -= OnFocusChanged;
        CloseWhenWorktreeIsRemoved(window, workspace);
    }

    private void CloseWhenWorktreeIsRemoved(Window window, IWorkspace workspace)
    {
        // The broker is a singleton of the root container, and a window scope has no WorktreeActions to follow with.
        var broker = services.GetRequiredService<WorktreeFocusBroker>();
        var follower = new WindowingSecondaryFocusFollower(window, workspace);
        broker.Register(follower);
        window.Closed += (_, _) => broker.Unregister(follower);
    }

    // Opens are serialized, so two requests at once never pick the same window to switch; the error is shown after the next one may start.
    private async Task<bool> OpenOneAtATimeAsync(string path, Func<RepoContext, Task> open)
    {
        GitError? failure = null;
        var opened = false;
        await opens.WaitAsync();
        try
        {
            var repo = await locator.OpenAsync(path, CancellationToken.None);
            await open(repo);
            opened = true;
        }
        catch (GitError error)
        {
            failure = error;
        }
        finally
        {
            opens.Release();
        }

        if (failure is not null)
        {
            await ReportOpenFailureAsync(failure);
        }

        return opened;
    }

    private Task<bool> OpenInShellAsync(string path, Func<WindowingShellEntry> pickShell)
    {
        return OpenOneAtATimeAsync(path, async repo =>
        {
            if (TryActivateShell(repo.WorktreeRoot))
            {
                return;
            }

            var target = pickShell();
            await target.Workspace.SwitchToAsync(repo.WorktreeRoot, CancellationToken.None);
            Present(target.Window);
        });
    }

    private WindowingShellEntry? SwitchableLastShell()
    {
        return lastShell is { } last && last.ViewModel.Gate.IsNormal ? last : null;
    }

    private WindowingShellEntry? FindEmptyShell()
    {
        return shells.Find(entry => entry.Workspace.Repo is null);
    }

    private WindowingShellEntry? FindShell(string worktreeKey)
    {
        return shells.Find(shell => shell.Workspace.WorktreeKey == worktreeKey);
    }

    private bool TryActivateShell(string worktreePath)
    {
        var entry = FindShell(WorkspaceKeys.ForWorktree(worktreePath));
        if (entry is null)
        {
            return false;
        }

        Present(entry.Window);
        return true;
    }

    private WindowingShellEntry CreateShell()
    {
        var scope = services.CreateScope();
        var window = scope.ServiceProvider.GetRequiredService<ShellWindow>();
        var entry = new WindowingShellEntry(
            window,
            scope.ServiceProvider.GetRequiredService<ShellViewModel>(),
            scope.ServiceProvider.GetRequiredService<IWorkspace>(),
            scope.ServiceProvider.GetRequiredService<IDialogService>());
        placement.Attach(window, shells.Count);
        shells.Add(entry);
        lastShell = entry;
        window.Activated += (_, _) => lastShell = entry;
        window.Closed += (_, _) =>
        {
            shells.Remove(entry);
            if (lastShell == entry)
            {
                lastShell = shells.LastOrDefault();
            }

            scope.Dispose();
        };
        return entry;
    }

    private async Task ReportOpenFailureAsync(GitError error)
    {
        var host = shells.Find(entry => entry.Window.IsActive) ?? shells.FirstOrDefault();
        if (host is null)
        {
            MessageBox.Show(error.Message, AppIdentity.Name, MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        await host.Dialogs.ShowErrorAsync(ErrorDialogRequest.FromException(OpenFailedTitle, error));
    }

    private void Present(Window window)
    {
        lastShell = shells.Find(entry => entry.Window == window) ?? lastShell;

        if (!window.IsVisible)
        {
            show(window);
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }
}
