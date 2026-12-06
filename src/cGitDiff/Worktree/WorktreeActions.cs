using System.IO;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Core.Worktree;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Platform;
using cGitDiff.Toasts;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.Worktree;

/// <summary>Every worktree action a user can start from the picker, a menu or the palette; one per window.</summary>
public sealed partial class WorktreeActions : IWorktreeFocusFollower, IDisposable
{
    private const string CancelText = "Cancel";
    private const string LockTitle = "Lock worktree";
    private const string LockIntro = "A locked worktree is never pruned or removed, even if its folder is temporarily missing (USB drive, network share).";
    private const string LockLabel = "Reason";
    private const string LockPlaceholder = "On the external SSD";
    private const string MoveTitle = "Move worktree";
    private const string MovePathLabel = "New folder";
    private const string MoveHint = "Runs git worktree move; open tabs follow the new path.";

    private readonly IWorkspace workspace;
    private readonly IWorktreeService worktrees;
    private readonly IStatusService status;
    private readonly RepoLocator locator;
    private readonly WorktreeActivityMonitor monitor;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;
    private readonly IWindowingService windows;
    private readonly IPlatformExternalLauncher launcher;
    private readonly PickerRefCache refCache;
    private readonly IHistoryLogService log;
    private readonly WorktreeFocusBroker focusBroker;

    public WorktreeActions(
        IWorkspace workspace,
        IWorktreeService worktrees,
        IStatusService status,
        RepoLocator locator,
        WorktreeActivityMonitor monitor,
        IOperationRunner runner,
        IDialogService dialogs,
        IToastService toasts,
        IWindowingService windows,
        IPlatformExternalLauncher launcher,
        PickerRefCache refCache,
        IHistoryLogService log,
        WorktreeFocusBroker focusBroker)
    {
        this.workspace = workspace;
        this.worktrees = worktrees;
        this.status = status;
        this.locator = locator;
        this.monitor = monitor;
        this.runner = runner;
        this.dialogs = dialogs;
        this.toasts = toasts;
        this.windows = windows;
        this.launcher = launcher;
        this.refCache = refCache;
        this.log = log;
        this.focusBroker = focusBroker;
        focusBroker.Register(this);
    }

    public bool HasRepository => workspace.Repo is not null;

    public string? FocusedWorktreeRoot => workspace.Repo?.WorktreeRoot;

    /// <summary>Switches this window to the worktree because the one it showed was removed, moved or pruned by a window.</summary>
    public async Task<bool> MoveFocusAsync(string path)
    {
        var result = await runner.RunWriteAsync($"Switch to {Path.GetFileName(Path.TrimEndingDirectorySeparator(path))}", false, token => workspace.SwitchToAsync(path, token));
        return result.IsSuccess;
    }

    public void Dispose()
    {
        focusBroker.Unregister(this);
    }

    /// <summary>Switches this window to the worktree, or brings forward the window that already shows it.</summary>
    public async Task SwitchToAsync(string path)
    {
        await windows.FocusWorktreeAsync(workspace, path);
    }

    public async Task OpenInNewWindowAsync(string path)
    {
        await windows.OpenShellAsync(path);
    }

    public void ShowInExplorer(string path)
    {
        launcher.ShowInExplorer(path);
    }

    public void OpenTerminal(string path)
    {
        launcher.OpenTerminal(path);
    }

    public async Task LockAsync(RepoWorktreeInfo worktree)
    {
        var dialog = new WorktreeTextDialogViewModel(LockIntro, LockLabel, LockPlaceholder, null, string.Empty, false, _ => null);
        if (!await dialogs.ShowCustomAsync(new CustomDialogRequest(LockTitle, dialog, "Lock", CancelText)) || await MainRepoAsync() is not { } main)
        {
            return;
        }

        var reason = dialog.Text.Trim();
        var text = reason.Length == 0 ? null : reason;
        var result = await runner.RunWriteAsync($"Lock {worktree.DisplayName}", false, token => worktrees.LockAsync(main, worktree.Path, text, token));
        if (result.IsSuccess)
        {
            toasts.Success("Worktree locked.");
        }
    }

    public async Task UnlockAsync(RepoWorktreeInfo worktree)
    {
        if (await MainRepoAsync() is not { } main)
        {
            return;
        }

        var result = await runner.RunWriteAsync($"Unlock {worktree.DisplayName}", false, token => worktrees.UnlockAsync(main, worktree.Path, token));
        if (result.IsSuccess)
        {
            toasts.Success("Worktree unlocked.");
        }
    }

    public async Task MoveAsync(RepoWorktreeInfo worktree)
    {
        var dialog = new WorktreeTextDialogViewModel(null, MovePathLabel, string.Empty, MoveHint, worktree.Path, true, MovePathProblem());
        if (!await dialogs.ShowCustomAsync(new CustomDialogRequest(MoveTitle, dialog, "Move", CancelText)) || await MainRepoAsync() is not { } main)
        {
            return;
        }

        var target = dialog.Text.Trim();
        var result = await runner.RunWriteAsync($"Move {worktree.DisplayName}", false, token => worktrees.MoveAsync(main, worktree.Path, target, token));
        if (result.IsSuccess)
        {
            toasts.Success("Worktree moved.");
            await focusBroker.MoveFocusAsync(worktree.Path, target);
        }
    }

    public async Task RepairAsync()
    {
        if (await MainRepoAsync() is not { } main)
        {
            return;
        }

        var result = await runner.RunWriteAsync("Repair worktrees", false, token => worktrees.RepairAsync(main, token));
        if (result.IsSuccess)
        {
            toasts.Success("Worktree links repaired.");
        }
    }

    /// <summary>The repository of the main worktree, from which every worktree command runs so the focused folder is never in use.</summary>
    private async Task<RepoContext?> MainRepoAsync()
    {
        if (workspace.Repo is not { } focused)
        {
            return null;
        }

        if (focused.IsMainWorktree)
        {
            return focused;
        }

        var main = monitor.Worktrees.FirstOrDefault(info => info.IsMain);
        if (main is null)
        {
            toasts.Error("The main worktree of this repository was not found.");
            return null;
        }

        var result = await runner.RunReadAsync("Open main worktree", token => locator.OpenAsync(main.Path, token));
        return result.IsSuccess ? result.Value : null;
    }

    private static Func<string, string?> MovePathProblem()
    {
        return text => text.Trim().Length == 0 || !Path.IsPathRooted(text.Trim()) ? "Enter the full path of the new folder." : null;
    }
}
