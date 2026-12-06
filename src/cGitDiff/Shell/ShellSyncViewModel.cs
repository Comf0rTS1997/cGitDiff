using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Dialogs;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Palette;
using cGitDiff.Safety;
using cGitDiff.Settings;
using cGitDiff.Toasts;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Shell;

/// <summary>The Fetch, Pull and Push buttons at the right end of the command bar: what they run, when they are off and why.</summary>
public sealed partial class ShellSyncViewModel : ObservableObject, IDisposable
{
    private const string FetchLabel = "Fetch";
    private const string PullLabel = "Pull";
    private const string PushLabel = "Push";
    private const string PullOptionsText = "Pull options";
    private const string PushOptionsText = "Push options";

    private const string NoRepositoryReason = "Open a repository first";
    private const string NoRemoteReason = "This repository has no remote";
    private const string DetachedReason = "HEAD is detached, so there is no branch to sync";
    private const string NoUpstreamReason = "This branch has no upstream";
    private const string UpstreamGoneReason = "The branch it tracks no longer exists on the server";
    private const string StateInProgressReason = "Finish the operation in progress first";
    private const string PullStoppedText = "The pull stopped because of conflicts. Resolve them to finish.";
    private const string PullUpToDateText = "Already up to date.";
    private const string PullDoneText = "Pulled from {0}.";
    private const string PushDoneText = "Pushed {0} to {1}.";
    private const string PushTagsDoneText = "Pushed all tags to {0}.";
    private const string FetchDoneText = "Fetched.";
    private const string ForcePushTitleFormat = "Force push {0}?";
    private const string ForcePushConsequenceFormat = "Your local {0} will replace {1}/{0} on the server. Git still refuses if someone pushed commits you have not fetched, but commits that only exist on the server are dropped from that branch.";
    private const string ForcePushAction = "force push";
    private const string CancelText = "Cancel";
    private const string PullModeGroup = "PullMode";
    private const int MenuPullOrder = 0;
    private const int MenuFetchOrder = 10;

    private static readonly string FetchToolTip = PaletteShortcuts.ToolTip("Fetch all remotes", PaletteShortcut.Fetch);

    private readonly IShellRepoMonitor monitor;
    private readonly ISyncService sync;
    private readonly IOperationRunner runner;
    private readonly ISafetyGuard safety;
    private readonly IToastService toasts;
    private readonly ISettingsStore settings;
    private readonly IWorkspace workspace;

    public ShellSyncViewModel(
        IShellRepoMonitor monitor,
        ISyncService sync,
        IOperationRunner runner,
        ISafetyGuard safety,
        IToastService toasts,
        ISettingsStore settings,
        IWorkspace workspace,
        IAppModeGate gate)
    {
        this.monitor = monitor;
        this.sync = sync;
        this.runner = runner;
        this.safety = safety;
        this.toasts = toasts;
        this.settings = settings;
        this.workspace = workspace;
        Gate = gate;
        monitor.Changed += OnSourceChanged;
        gate.ModeChanged += OnSourceChanged;
        settings.Changed += OnSettingsChanged;
    }

    public IAppModeGate Gate { get; }

    public int Behind => monitor.Current.Behind;

    public int Ahead => monitor.Current.Ahead;

    public bool HasBehind => Behind > 0;

    public bool HasAhead => Ahead > 0;

    /// <summary>A dot on Push marks a branch that was never published.</summary>
    public bool ShowUnpublishedDot => monitor.Current.Branch is not null && !monitor.Current.HasUpstream && monitor.Current.HasRemote && !HasAhead;

    public bool CanFetch => FetchDisabledReason is null;

    public bool CanPull => PullDisabledReason is null;

    public bool CanPush => PushDisabledReason is null;

    public bool CanPushTags => PushTagsDisabledReason is null;

    /// <summary>The push options open when either a push or a tags-only push is possible.</summary>
    public bool CanOpenPushMenu => CanPush || CanPushTags;

    public string FetchButtonToolTip => FetchDisabledReason is { } reason ? $"Fetch — {reason}" : FetchToolTip;

    public string PullButtonToolTip => PullDisabledReason is { } reason ? $"Pull — {reason}" : PullEnabledToolTip();

    public string PushButtonToolTip => PushDisabledReason is { } reason ? $"Push — {reason}" : PushEnabledToolTip();

    public string PullMenuToolTip => PullDisabledReason is { } reason ? $"{PullOptionsText} — {reason}" : PullOptionsText;

    /// <summary>The push options stay open for a tags-only push, so the reason shows only when nothing can be pushed.</summary>
    public string PushMenuToolTip => !CanOpenPushMenu && PushDisabledReason is { } reason ? $"{PushOptionsText} — {reason}" : PushOptionsText;

    private string? FetchDisabledReason => CommonReason() ?? (monitor.Current.HasRemote ? null : NoRemoteReason);

    private string? PullDisabledReason
    {
        get
        {
            var snapshot = monitor.Current;
            if (CommonReason() is { } common)
            {
                return common;
            }

            if (snapshot.State.IsInProgress)
            {
                return StateInProgressReason;
            }

            if (snapshot.UpstreamGone)
            {
                return UpstreamGoneReason;
            }

            return snapshot.HasUpstream ? null : NoUpstreamReason;
        }
    }

    // Tags belong to no branch, so a detached HEAD can push them; they only need a remote.
    private string? PushTagsDisabledReason => CommonReason() ?? (monitor.Current.HasRemote ? null : NoRemoteReason);

    private string? PushDisabledReason
    {
        get
        {
            var snapshot = monitor.Current;
            if (CommonReason() is { } common)
            {
                return common;
            }

            if (snapshot.IsDetached)
            {
                return DetachedReason;
            }

            return snapshot.HasUpstream || snapshot.HasRemote ? null : NoRemoteReason;
        }
    }

    public IReadOnlyList<MenuItemModel> BuildPullMenu()
    {
        var defaultMode = settings.Get<SettingsGit>().PullDefault;
        return
        [
            PullMenuItem("Pull (fast-forward only)", SymbolRegular.ArrowDownload24, SyncPullMode.FfOnly, defaultMode, MenuPullOrder),
            PullMenuItem("Pull and merge", SymbolRegular.BranchFork24, SyncPullMode.Merge, defaultMode, MenuPullOrder + 1),
            PullMenuItem("Pull and rebase", SymbolRegular.ArrowRepeatAll24, SyncPullMode.Rebase, defaultMode, MenuPullOrder + 2),
            MenuItemModel.Separator(),
            new MenuItemModel
            {
                Header = "Fetch only",
                Icon = SymbolRegular.ArrowSync24,
                ShortcutText = PaletteShortcuts.Text(PaletteShortcut.Fetch),
                Command = FetchCommand,
                IsEnabled = CanFetch,
                DisabledReason = FetchDisabledReason,
                Order = MenuFetchOrder,
            },
        ];
    }

    public IReadOnlyList<MenuItemModel> BuildPushMenu()
    {
        var snapshot = monitor.Current;
        var pushHeader = snapshot.HasUpstream ? $"Push to {snapshot.Upstream}" : snapshot.Branch is null ? "Push" : $"Publish to {snapshot.PushRemote}/{snapshot.Branch}";
        return
        [
            new MenuItemModel
            {
                Header = pushHeader,
                Icon = SymbolRegular.ArrowUpload24,
                Command = PushCommand,
                IsEnabled = CanPush,
                DisabledReason = PushDisabledReason,
            },
            new MenuItemModel
            {
                Header = "Force push (with lease)…",
                Icon = SymbolRegular.Warning24,
                Command = ForcePushCommand,
                IsDanger = true,
                IsEnabled = CanPush,
                DisabledReason = PushDisabledReason,
            },
            MenuItemModel.Separator(),
            new MenuItemModel
            {
                Header = "Push all tags",
                Icon = SymbolRegular.Tag24,
                Command = PushTagsCommand,
                IsEnabled = CanPushTags,
                DisabledReason = PushTagsDisabledReason,
            },
        ];
    }

    public void Dispose()
    {
        monitor.Changed -= OnSourceChanged;
        Gate.ModeChanged -= OnSourceChanged;
        settings.Changed -= OnSettingsChanged;
    }

    [RelayCommand(CanExecute = nameof(CanFetch))]
    private async Task FetchAsync()
    {
        var repo = workspace.Repo;
        if (repo is null)
        {
            return;
        }

        var request = new SyncFetchRequest(null, settings.Get<SettingsGit>().PruneOnFetch);
        var result = await runner.RunAsync(new OperationRequest<bool>(
            FetchLabel,
            async (progress, token) =>
            {
                await sync.FetchAsync(repo, request, progress, token);
                return true;
            },
            RepoChangeFlags.Refs));
        if (result.IsSuccess)
        {
            toasts.Success(FetchDoneText);
        }
    }

    [RelayCommand(CanExecute = nameof(CanPull))]
    private Task PullAsync()
    {
        return PullWithModeAsync(settings.Get<SettingsGit>().PullDefault);
    }

    [RelayCommand(CanExecute = nameof(CanPull))]
    private async Task PullWithModeAsync(SyncPullMode mode)
    {
        var repo = workspace.Repo;
        var upstream = monitor.Current.Upstream;
        if (repo is null || upstream is null)
        {
            return;
        }

        OperationState? state = null;
        string? cancelled = null;

        // The merge step cannot be stopped safely, so Cancel turns off with the reason while it runs.
        var request = new SyncPullRequest(mode, settings.Get<SettingsGit>().PruneOnFetch)
        {
            Phases = new Progress<SyncPullPhase>(phase => state?.SetCancelDisabledReason(phase.CancelDisabledReason())),
        };
        var result = await runner.RunAsync(new OperationRequest<MergeOperationOutcome>(
            PullLabel,
            async (progress, token) =>
            {
                try
                {
                    return await sync.PullAsync(repo, request, progress, token);
                }
                catch (SyncPullCancelledException stopped)
                {
                    cancelled = stopped.Message;
                    throw;
                }
            },
            RepoChangeFlags.All)
        {
            OfferAutostash = true,
            Started = started => state = started,
            CancelMessage = () => cancelled,
        });
        if (result.IsSuccess)
        {
            ReportPull(result.Value, upstream);
        }
    }

    [RelayCommand(CanExecute = nameof(CanPush))]
    private Task PushAsync()
    {
        return PushCoreAsync(false);
    }

    [RelayCommand(CanExecute = nameof(CanPush))]
    private async Task ForcePushAsync()
    {
        var snapshot = monitor.Current;
        if (snapshot.Branch is null || snapshot.PushRemote is null)
        {
            return;
        }

        // The branch that changes on the server is the one that must not be protected, which is the upstream's when its name differs.
        var destination = DestinationOf(snapshot);
        if (!await safety.ConfirmProtectedBranchAsync(destination, ForcePushAction))
        {
            return;
        }

        var request = new DangerDialogRequest(
            string.Format(ForcePushTitleFormat, destination),
            string.Format(ForcePushConsequenceFormat, destination, snapshot.PushRemote),
            "Force push",
            CancelText);
        if (await safety.ConfirmDestructiveAsync(SafetyAction.ForcePush, request))
        {
            await PushCoreAsync(true);
        }
    }

    [RelayCommand(CanExecute = nameof(CanPushTags))]
    private async Task PushTagsAsync()
    {
        var repo = workspace.Repo;
        var remote = monitor.Current.PushRemote;
        if (repo is null || remote is null)
        {
            return;
        }

        if (await RunPushAsync(repo, SyncPushRequest.ForTags(remote), RepoChangeFlags.Refs))
        {
            toasts.Success(string.Format(PushTagsDoneText, remote));
        }
    }

    private async Task PushCoreAsync(bool forceWithLease)
    {
        var repo = workspace.Repo;
        var snapshot = monitor.Current;
        if (repo is null || snapshot.Branch is null || snapshot.PushRemote is null)
        {
            return;
        }

        // A branch whose upstream has another name pushes to that name, so the upstream is the branch that moves.
        var request = new SyncPushRequest(snapshot.PushRemote, snapshot.Branch, !snapshot.HasUpstream, forceWithLease, false)
        {
            Destination = SyncPushDestination.For(snapshot.Branch, snapshot.Upstream, snapshot.PushRemote),
        };
        if (await RunPushAsync(repo, request, RepoChangeFlags.Refs | RepoChangeFlags.Config))
        {
            toasts.Success(string.Format(PushDoneText, snapshot.Branch, DestinationOf(snapshot)));
        }
    }

    private async Task<bool> RunPushAsync(RepoContext repo, SyncPushRequest request, RepoChangeFlags refresh)
    {
        var result = await runner.RunAsync(new OperationRequest<bool>(
            PushLabel,
            async (progress, token) =>
            {
                await sync.PushAsync(repo, request, progress, token);
                return true;
            },
            refresh));
        return result.IsSuccess;
    }

    private static string DestinationOf(ShellRepoSnapshot snapshot)
    {
        return SyncPushDestination.For(snapshot.Branch!, snapshot.Upstream, snapshot.PushRemote!) ?? snapshot.Branch!;
    }

    private void ReportPull(MergeOperationOutcome outcome, string upstream)
    {
        switch (outcome)
        {
            case MergeOperationOutcome.Stopped:
                toasts.Warning(PullStoppedText);
                break;
            case MergeOperationOutcome.NothingToDo:
                toasts.Info(PullUpToDateText);
                break;
            default:
                toasts.Success(string.Format(PullDoneText, upstream));
                break;
        }
    }

    private MenuItemModel PullMenuItem(string header, SymbolRegular icon, SyncPullMode mode, SyncPullMode defaultMode, int order)
    {
        return new MenuItemModel
        {
            Header = header,
            Icon = icon,
            Command = PullWithModeCommand,
            CommandParameter = mode,
            IsChecked = mode == defaultMode,
            RadioGroup = PullModeGroup,
            IsEnabled = CanPull,
            DisabledReason = PullDisabledReason,
            Order = order,
        };
    }

    private string? CommonReason()
    {
        if (!monitor.Current.HasRepo)
        {
            return NoRepositoryReason;
        }

        return Gate.IsNormal ? null : Gate.DisabledReason;
    }

    private string PullEnabledToolTip()
    {
        var snapshot = monitor.Current;
        var mode = settings.Get<SettingsGit>().PullDefault;
        var behind = snapshot.Behind > 0 ? $" — {snapshot.Behind} behind" : string.Empty;
        return $"Pull from {snapshot.Upstream} ({DescribeMode(mode)}){behind} ({PaletteShortcuts.Text(PaletteShortcut.Pull)})";
    }

    private string PushEnabledToolTip()
    {
        var snapshot = monitor.Current;
        if (snapshot.HasUpstream)
        {
            var ahead = snapshot.Ahead > 0 ? $" — {snapshot.Ahead} ahead" : string.Empty;
            return $"Push to {snapshot.Upstream}{ahead} ({PaletteShortcuts.Text(PaletteShortcut.Push)})";
        }

        return $"Push — publish this branch to {snapshot.PushRemote} ({PaletteShortcuts.Text(PaletteShortcut.Push)})";
    }

    private static string DescribeMode(SyncPullMode mode) => mode switch
    {
        SyncPullMode.Merge => "merge",
        SyncPullMode.Rebase => "rebase",
        _ => "fast-forward only",
    };

    private void OnSourceChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(string.Empty);
        FetchCommand.NotifyCanExecuteChanged();
        PullCommand.NotifyCanExecuteChanged();
        PullWithModeCommand.NotifyCanExecuteChanged();
        PushCommand.NotifyCanExecuteChanged();
        ForcePushCommand.NotifyCanExecuteChanged();
        PushTagsCommand.NotifyCanExecuteChanged();
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Affects<SettingsGit>())
        {
            OnPropertyChanged(nameof(PullButtonToolTip));
        }
    }
}
