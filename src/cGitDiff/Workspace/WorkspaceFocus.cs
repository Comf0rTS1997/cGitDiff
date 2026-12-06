using cGitDiff.Core.Repo;
using cGitDiff.Platform;
using cGitDiff.Settings;
using cGitDiff.Shell;

namespace cGitDiff.Workspace;

/// <summary>Holds the focused worktree of one window and its watcher, and moves the focus on request.</summary>
public sealed class WorkspaceFocus : IWorkspace, IDisposable
{
    private readonly RepoLocator locator;
    private readonly IRepoWatcherFactory watchers;
    private readonly IPlatformUiDispatcher dispatcher;
    private readonly ISettingsStore settings;
    private readonly TimeProvider time;
    private RepoWatcher? watcher;

    public WorkspaceFocus(RepoLocator locator, IRepoWatcherFactory watchers, IPlatformUiDispatcher dispatcher, ISettingsStore settings, TimeProvider time)
    {
        this.locator = locator;
        this.watchers = watchers;
        this.dispatcher = dispatcher;
        this.settings = settings;
        this.time = time;
    }

    public event EventHandler? FocusChanged;

    public event EventHandler<RepoChangedEventArgs>? RepositoryChanged;

    public RepoContext? Repo { get; private set; }

    public string? WorktreeKey => Repo is null ? null : WorkspaceKeys.ForWorktree(Repo.WorktreeRoot);

    public async Task SwitchToAsync(string path, CancellationToken cancellationToken)
    {
        var repo = await locator.OpenAsync(path, cancellationToken);
        if (repo.Equals(Repo))
        {
            return;
        }

        Attach(repo);
        settings.Update<ShellSettings>(current => current.WithRecent(repo.WorktreeRoot, time.GetLocalNow()));
        FocusChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Focuses a worktree the caller already located, without touching the recent list; a secondary window uses it to share its worktree's state at once.</summary>
    public void FocusOn(RepoContext repo)
    {
        if (repo.Equals(Repo))
        {
            return;
        }

        Attach(repo);
        FocusChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Close()
    {
        if (Repo is null)
        {
            return;
        }

        Detach();
        Repo = null;
        FocusChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RequestRefresh(RepoChangeFlags flags)
    {
        watcher?.NotifyNow(flags);
    }

    public void Dispose()
    {
        Detach();
    }

    private void Attach(RepoContext repo)
    {
        Detach();
        Repo = repo;
        watcher = watchers.Create(repo);
        watcher.Changed += OnWatcherChanged;
    }

    private void Detach()
    {
        if (watcher is null)
        {
            return;
        }

        watcher.Changed -= OnWatcherChanged;
        watcher.Dispose();
        watcher = null;
    }

    private void OnWatcherChanged(object? sender, RepoChangedEventArgs e)
    {
        dispatcher.Post(() =>
        {
            if (ReferenceEquals(sender, watcher))
            {
                RepositoryChanged?.Invoke(this, e);
            }
        });
    }
}
