using cGitDiff.Core.Status;
using cGitDiff.Settings;
using cGitDiff.Workspace;

namespace cGitDiff.Changes;

/// <summary>One door to everything the Changes page remembers: global settings and the state of the focused worktree.</summary>
public sealed class ChangesStateStore
{
    private readonly IWorkspace workspace;
    private readonly IWorkspaceViewState viewState;
    private readonly ISettingsStore settings;

    public ChangesStateStore(IWorkspace workspace, IWorkspaceViewState viewState, ISettingsStore settings)
    {
        this.workspace = workspace;
        this.viewState = viewState;
        this.settings = settings;
    }

    public ChangesCommitMode CommitMode => settings.Get<ChangesSettings>().CommitMode;

    public bool ShowAsTree => settings.Get<ChangesSettings>().ShowAsTree;

    public StatusUntrackedMode Untracked => settings.Get<ChangesSettings>().Untracked;

    /// <summary>The key of the worktree focused right now; a page captures it once so it saves under its own worktree later.</summary>
    public string? CurrentKey => workspace.WorktreeKey;

    public ChangesViewState ViewOf(string? worktreeKey)
    {
        return worktreeKey is null ? new ChangesViewState() : viewState.Get<ChangesViewState>(worktreeKey);
    }

    public void SetCommitMode(ChangesCommitMode mode)
    {
        settings.Update<ChangesSettings>(current => current with { CommitMode = mode });
    }

    public void SetShowAsTree(bool showAsTree)
    {
        settings.Update<ChangesSettings>(current => current with { ShowAsTree = showAsTree });
    }

    public void UpdateView(string? worktreeKey, Func<ChangesViewState, ChangesViewState> change)
    {
        if (worktreeKey is not null)
        {
            viewState.Update(worktreeKey, change);
        }
    }
}
