using cGitDiff.Core.Branch;
using cGitDiff.Core.History;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Dialogs;
using cGitDiff.History;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Safety;
using cGitDiff.Toasts;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.Branch;

/// <summary>Every branch action a user can start from the picker, a ref menu or the palette; one per window.</summary>
public sealed partial class BranchActions
{
    private const string HeadRevision = "HEAD";
    private const string DefaultRemote = "origin";
    private const string CancelText = "Cancel";

    private readonly IWorkspace workspace;
    private readonly IBranchService branches;
    private readonly IMergeService merges;
    private readonly ISyncService sync;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly ISafetyGuard safety;
    private readonly IToastService toasts;
    private readonly IWorkspaceNavigator navigator;
    private readonly IWindowingService windows;
    private readonly PickerRefCache refCache;
    private readonly IHistoryLogService log;
    private readonly IOperationUndo undo;

    public BranchActions(
        IWorkspace workspace,
        IBranchService branches,
        IMergeService merges,
        ISyncService sync,
        IOperationRunner runner,
        IDialogService dialogs,
        ISafetyGuard safety,
        IToastService toasts,
        IWorkspaceNavigator navigator,
        IWindowingService windows,
        PickerRefCache refCache,
        IHistoryLogService log,
        IOperationUndo undo)
    {
        this.workspace = workspace;
        this.branches = branches;
        this.merges = merges;
        this.sync = sync;
        this.runner = runner;
        this.dialogs = dialogs;
        this.safety = safety;
        this.toasts = toasts;
        this.navigator = navigator;
        this.windows = windows;
        this.refCache = refCache;
        this.log = log;
        this.undo = undo;
    }

    public bool HasRepository => workspace.Repo is not null;

    /// <summary>Switches the window to the worktree that has the branch, because git allows a branch in one worktree only.</summary>
    public async Task SwitchToWorktreeAsync(string worktreePath)
    {
        await windows.FocusWorktreeAsync(workspace, worktreePath);
    }

    public async Task ShowInHistoryAsync(string refName)
    {
        await navigator.NavigateAsync(WorkspacePageKeys.History, new HistoryPageRequest(null, refName));
    }

    private static string RemoteOf(string remoteBranch, RepoRefs? refs)
    {
        var known = refs?.RemoteBranches.FirstOrDefault(remote => remote.Name == remoteBranch);
        return known?.Remote ?? remoteBranch[..Math.Max(remoteBranch.IndexOf('/'), 0)];
    }

    private static string LocalNameOf(string remoteBranch, RepoRefs? refs)
    {
        var known = refs?.RemoteBranches.FirstOrDefault(remote => remote.Name == remoteBranch);
        return known?.BranchName ?? remoteBranch[(remoteBranch.IndexOf('/') + 1)..];
    }
}
