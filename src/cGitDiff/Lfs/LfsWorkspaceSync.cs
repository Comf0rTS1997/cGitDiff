using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;
using cGitDiff.Workspace;

namespace cGitDiff.Lfs;

/// <summary>Keeps the lock cache in step with a window: stale after ref or config changes, and a refresh when new locks arrive.</summary>
public sealed class LfsWorkspaceSync : IDisposable
{
    private const RepoChangeFlags InvalidatingChanges = RepoChangeFlags.Refs | RepoChangeFlags.Config;

    private readonly IWorkspace workspace;
    private readonly ILfsService lfs;

    public LfsWorkspaceSync(IWorkspace workspace, ILfsService lfs)
    {
        this.workspace = workspace;
        this.lfs = lfs;
        workspace.RepositoryChanged += OnRepositoryChanged;
        lfs.LocksChanged += OnLocksChanged;
    }

    public void Dispose()
    {
        workspace.RepositoryChanged -= OnRepositoryChanged;
        lfs.LocksChanged -= OnLocksChanged;
    }

    private void OnRepositoryChanged(object? sender, RepoChangedEventArgs e)
    {
        if ((e.Flags & InvalidatingChanges) != 0 && workspace.Repo is { } repo)
        {
            lfs.InvalidateLocks(repo);
        }
    }

    // A WorkingTree refresh re-reads the marks without touching the lock cache, so this cannot loop.
    private void OnLocksChanged(object? sender, LfsLocksChangedEventArgs e)
    {
        if (workspace.Repo is { } repo && repo.Equals(e.Repo))
        {
            workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        }
    }
}
