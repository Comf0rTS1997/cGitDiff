using cGitDiff.Core.Repo;
using cGitDiff.Workspace;

namespace cGitDiff.Picker;

/// <summary>Keeps the last read refs of the focused worktree so menus, which are built synchronously, can look branches up.</summary>
public sealed class PickerRefCache : IDisposable
{
    private readonly IRepoRefService refs;
    private readonly IWorkspace workspace;

    public PickerRefCache(IRepoRefService refs, IWorkspace workspace)
    {
        this.refs = refs;
        this.workspace = workspace;
        workspace.FocusChanged += OnFocusChanged;
    }

    /// <summary>The refs of the last read, or null before the first read and after the focus moved.</summary>
    public RepoRefs? Latest { get; private set; }

    public async Task<RepoRefs> RefreshAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        var snapshot = await refs.GetRefsAsync(repo, cancellationToken);
        if (repo.Equals(workspace.Repo))
        {
            Latest = snapshot;
        }

        return snapshot;
    }

    public void Dispose()
    {
        workspace.FocusChanged -= OnFocusChanged;
    }

    private void OnFocusChanged(object? sender, EventArgs e)
    {
        Latest = null;
    }
}
