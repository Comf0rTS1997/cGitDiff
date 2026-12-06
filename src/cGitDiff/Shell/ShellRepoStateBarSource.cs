using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Core.Worktree;
using cGitDiff.Conflict;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Palette;
using cGitDiff.Platform;
using cGitDiff.Rebase;
using cGitDiff.Toasts;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Controls;

namespace cGitDiff.Shell;

/// <summary>The bars the shell itself owns: merge, rebase, cherry-pick, revert and am in progress, conflicts, a detached HEAD and a diverged branch.</summary>
public sealed class ShellRepoStateBarSource : IShellStateBarSource, IDisposable
{
    public const string NewBranchCommandId = "branch.new";

    private const int ConflictOrder = 0;
    private const int DetachedOrder = 10;
    private const int DivergedOrder = 20;
    private const int LockedOrder = 30;
    private const string ResolveFirstReason = "Resolve the conflicts first";
    private const string AbortConfirm = "Abort";
    private const string CancelText = "Cancel";
    private const string ContinueFailedFormat = "{0} stopped again; check the bar for what is left.";
    private const string UnlockLabel = "Unlock worktree";
    private const string UnlockedText = "Worktree unlocked.";

    private readonly IShellRepoMonitor monitor;
    private readonly IMergeService merge;
    private readonly RebaseContinuation continuation;
    private readonly IWorkspaceNavigator navigator;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;
    private readonly IServiceProvider services;
    private readonly IPlatformUiDispatcher dispatcher;
    private readonly ShellSyncViewModel sync;
    private readonly IWorktreeService worktrees;
    private IReadOnlyList<ShellStateBarEntry> entries = [];

    public ShellRepoStateBarSource(
        IShellRepoMonitor monitor,
        IMergeService merge,
        RebaseContinuation continuation,
        IWorkspaceNavigator navigator,
        IOperationRunner runner,
        IDialogService dialogs,
        IToastService toasts,
        IServiceProvider services,
        IPlatformUiDispatcher dispatcher,
        ShellSyncViewModel sync,
        IWorktreeService worktrees)
    {
        this.monitor = monitor;
        this.merge = merge;
        this.continuation = continuation;
        this.navigator = navigator;
        this.runner = runner;
        this.dialogs = dialogs;
        this.toasts = toasts;
        this.services = services;
        this.dispatcher = dispatcher;
        this.sync = sync;
        this.worktrees = worktrees;
        monitor.Changed += OnMonitorChanged;
    }

    public event EventHandler? Changed;

    public IReadOnlyList<ShellStateBarEntry> Entries => entries;

    public void Dispose()
    {
        monitor.Changed -= OnMonitorChanged;
    }

    /// <summary>The bars for a snapshot; public so the texts can be tested without a window.</summary>
    public IReadOnlyList<ShellStateBarEntry> Build(ShellRepoSnapshot snapshot)
    {
        var result = new List<ShellStateBarEntry>();
        if (!snapshot.HasRepo)
        {
            return result;
        }

        if (snapshot.State.IsInProgress)
        {
            result.Add(BuildInProgress(snapshot));
        }
        else if (snapshot.HasConflicts)
        {
            result.Add(BuildLooseConflicts(snapshot));
        }
        else if (snapshot.IsDetached && !snapshot.State.IsBisecting)
        {
            result.Add(BuildDetached(snapshot));
        }
        else if (snapshot.IsLocked)
        {
            result.Add(BuildLocked(snapshot));
        }

        if (snapshot.Ahead > 0 && snapshot.Behind > 0 && !snapshot.State.IsInProgress)
        {
            result.Add(BuildDiverged(snapshot));
        }

        return result;
    }

    private ShellStateBarEntry BuildInProgress(ShellRepoSnapshot snapshot)
    {
        var kind = snapshot.State.Kind;
        var repo = snapshot.Repo!;
        var actions = new List<ShellStateBarAction>();
        if (snapshot.HasConflicts)
        {
            actions.Add(ResolveAction(snapshot.ConflictPaths.Count, ConflictToolTip(snapshot)));
        }

        actions.Add(new ShellStateBarAction(ContinueLabel(kind), new AsyncRelayCommand(() => ContinueAsync(repo, kind), () => !snapshot.HasConflicts))
        {
            ToolTip = snapshot.HasConflicts ? ResolveFirstReason : null,
        });
        if (kind != RepoStateKind.Merge)
        {
            actions.Add(new ShellStateBarAction(SkipLabel(kind), new AsyncRelayCommand(() => SkipAsync(repo, kind))));
        }

        actions.Add(new ShellStateBarAction(AbortLabel(kind), new AsyncRelayCommand(() => AbortAsync(repo, kind))));
        return new ShellStateBarEntry($"state.{kind}", ShellStateBarSeverity.Warning, ShellRepoStateBarTexts.InProgress(snapshot), actions)
        {
            Order = ConflictOrder,
            Icon = InProgressIcon(kind),
        };
    }

    private ShellStateBarEntry BuildLooseConflicts(ShellRepoSnapshot snapshot)
    {
        var text = ShellRepoStateBarTexts.LooseConflicts(snapshot.ConflictPaths.Count);
        var actions = new[] { ResolveAction(snapshot.ConflictPaths.Count, null) };
        return new ShellStateBarEntry("state.conflicts", ShellStateBarSeverity.Warning, text, actions) { Order = ConflictOrder, Icon = SymbolRegular.Merge24 };
    }

    private ShellStateBarEntry BuildDetached(ShellRepoSnapshot snapshot)
    {
        var id = snapshot.Head is { } head ? ShellFormat.ShortId(head.Id) : ShellFormat.ShortId(snapshot.State.Head.Id);
        var text = ShellRepoStateBarTexts.Detached(id);
        var create = new RelayCommand(RunNewBranch, HasNewBranchCommand);
        var actions = new[] { new ShellStateBarAction("Create branch here", create) };
        return new ShellStateBarEntry("state.detached", ShellStateBarSeverity.Informational, text, actions) { Order = DetachedOrder };
    }

    private ShellStateBarEntry BuildLocked(ShellRepoSnapshot snapshot)
    {
        var text = ShellRepoStateBarTexts.Locked(snapshot.LockReason);
        var actions = new[] { new ShellStateBarAction("Unlock", new AsyncRelayCommand(() => UnlockAsync(snapshot.Repo!))) };
        return new ShellStateBarEntry("state.locked", ShellStateBarSeverity.Informational, text, actions) { Order = LockedOrder, Icon = SymbolRegular.LockClosed24 };
    }

    private async Task UnlockAsync(RepoContext repo)
    {
        var result = await runner.RunAsync(new OperationRequest<bool>(
            UnlockLabel,
            async (_, token) =>
            {
                await worktrees.UnlockAsync(repo, repo.WorktreeRoot, token);
                return true;
            },
            RepoChangeFlags.All));
        if (result.IsSuccess)
        {
            toasts.Success(UnlockedText);
        }
    }

    private ShellStateBarEntry BuildDiverged(ShellRepoSnapshot snapshot)
    {
        var text = ShellRepoStateBarTexts.Diverged(snapshot.Upstream, snapshot.Ahead, snapshot.Behind);
        var actions = new[]
        {
            new ShellStateBarAction("Pull and rebase", new RelayCommand(() => sync.PullWithModeCommand.Execute(SyncPullMode.Rebase))),
            new ShellStateBarAction("Pull and merge", new RelayCommand(() => sync.PullWithModeCommand.Execute(SyncPullMode.Merge))),
        };
        return new ShellStateBarEntry("state.diverged", ShellStateBarSeverity.Informational, text, actions) { Order = DivergedOrder };
    }

    // The demo's glyph per operation; the others keep the one their severity brings.
    private static SymbolRegular? InProgressIcon(RepoStateKind kind) => kind switch
    {
        RepoStateKind.Rebase => SymbolRegular.ArrowRepeatAll24,
        RepoStateKind.Merge => SymbolRegular.BranchFork24,
        RepoStateKind.Revert => SymbolRegular.ArrowUndo24,
        RepoStateKind.CherryPick => SymbolRegular.Branch24,
        _ => null,
    };

    private ShellStateBarAction ResolveAction(int conflictCount, string? toolTip)
    {
        return new ShellStateBarAction(ShellRepoStateBarTexts.ResolveLabel(conflictCount), new AsyncRelayCommand(ResolveAsync))
        {
            Appearance = ShellStateBarActionAppearance.Accent,
            Icon = SymbolRegular.Merge24,
            ToolTip = toolTip,
        };
    }

    private static string ConflictToolTip(ShellRepoSnapshot snapshot)
    {
        return $"Open the conflict page ({snapshot.ConflictPaths.Count})";
    }

    private static string ContinueLabel(RepoStateKind kind) => kind == RepoStateKind.Merge ? "Commit merge" : "Continue";

    private static string SkipLabel(RepoStateKind kind) => kind == RepoStateKind.Rebase ? "Skip commit" : "Skip";

    private static string AbortLabel(RepoStateKind kind) => kind == RepoStateKind.Merge ? "Abort merge" : "Abort";

    private static string KindName(RepoStateKind kind) => kind switch
    {
        RepoStateKind.CherryPick => "cherry-pick",
        RepoStateKind.Am => "patch series",
        _ => kind.ToString().ToLowerInvariant(),
    };

    private Task ResolveAsync()
    {
        return navigator.NavigateAsync(WorkspacePageKeys.Conflict, new ConflictPageRequest(null));
    }

    private async Task ContinueAsync(RepoContext repo, RepoStateKind kind)
    {
        var result = await runner.RunAsync(new OperationRequest<MergeOperationOutcome>(
            $"Continue {KindName(kind)}",
            (_, token) => continuation.ContinueAsync(repo, kind, token),
            RepoChangeFlags.All));
        ReportStopped(result, kind);
    }

    private async Task SkipAsync(RepoContext repo, RepoStateKind kind)
    {
        var result = await runner.RunAsync(new OperationRequest<MergeOperationOutcome>(
            $"Skip in {KindName(kind)}",
            (_, token) => continuation.SkipAsync(repo, kind, token),
            RepoChangeFlags.All));
        ReportStopped(result, kind);
    }

    private async Task AbortAsync(RepoContext repo, RepoStateKind kind)
    {
        var request = new DangerDialogRequest(
            $"Abort the {KindName(kind)}?",
            $"The {KindName(kind)} stops and your working tree goes back to how it was before it started. Work done during it, including resolved conflicts, is lost.",
            AbortConfirm,
            CancelText);
        if (!await dialogs.ConfirmDangerAsync(request))
        {
            return;
        }

        await runner.RunAsync(new OperationRequest<bool>(
            $"Abort {KindName(kind)}",
            async (_, token) =>
            {
                await merge.AbortAsync(repo, kind, token);
                return true;
            },
            RepoChangeFlags.All));
    }

    private void ReportStopped(OperationRunResult<MergeOperationOutcome> result, RepoStateKind kind)
    {
        if (result.IsSuccess && result.Value == MergeOperationOutcome.Stopped)
        {
            toasts.Warning(string.Format(ContinueFailedFormat, KindName(kind)));
        }
    }

    private PaletteCommand? FindNewBranch()
    {
        // Resolved on click because the registry is built from sources that include this window's shell.
        var registry = services.GetRequiredService<PaletteCommandRegistry>();
        return registry.Commands.FirstOrDefault(command => command.Id == NewBranchCommandId);
    }

    private bool HasNewBranchCommand()
    {
        return FindNewBranch() is not null;
    }

    private void RunNewBranch()
    {
        var command = FindNewBranch();
        if (command is not null && command.Command.CanExecute(null))
        {
            command.Command.Execute(null);
        }
    }

    private void OnMonitorChanged(object? sender, EventArgs e)
    {
        dispatcher.Post(() =>
        {
            entries = Build(monitor.Current);
            Changed?.Invoke(this, EventArgs.Empty);
        });
    }
}
