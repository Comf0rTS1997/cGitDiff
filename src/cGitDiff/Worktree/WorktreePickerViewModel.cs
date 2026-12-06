using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Picker;
using cGitDiff.Toasts;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Worktree;

/// <summary>The worktree picker of the status bar: the button's label and badge, and one row per worktree of the repository.</summary>
public sealed partial class WorktreePickerViewModel : PickerViewModel
{
    private const string DefaultLabel = "Worktree";
    private static readonly string DefaultToolTip = PaletteShortcuts.ToolTip("Worktree", PaletteShortcut.WorktreePicker);
    private const string MainWorktreeLabel = "main worktree";
    private const string DetachedPrefix = "detached ";
    private const int ShortIdLength = 7;
    private const string MissingText = "folder missing";

    private readonly WorktreeActivityMonitor monitor;
    private readonly WorktreeActions actions;

    [ObservableProperty]
    private string label = DefaultLabel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBadge))]
    private int badgeCount;

    public WorktreePickerViewModel(
        PickerCoordinator coordinator,
        IWorkspace workspace,
        IAppModeGate gate,
        IToastService toasts,
        WorktreeActivityMonitor monitor,
        WorktreeActions actions)
        : base(coordinator, workspace, gate, toasts)
    {
        this.monitor = monitor;
        this.actions = actions;
        NormalToolTip = DefaultToolTip;
        monitor.Changed += OnMonitorChanged;
    }

    public override string Title => "Worktrees";

    public override string FilterPlaceholder => "Filter worktrees";

    public override string AddToolTip => "Add worktree";

    /// <summary>True when other worktrees hold changes or an unfinished operation, which the button flags.</summary>
    public bool HasBadge => BadgeCount > 0;

    protected override string EmptyText => "No worktrees.";

    protected override RepoChangeFlags ReloadOn => RepoChangeFlags.Refs | RepoChangeFlags.State;

    public override void Dispose()
    {
        monitor.Changed -= OnMonitorChanged;
        base.Dispose();
    }

    protected override Task LoadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return monitor.RefreshAsync(true, cancellationToken);
    }

    protected override void UpdateSummary()
    {
        var repo = Workspace.Repo;
        Label = repo is null ? DefaultLabel : repo.IsMainWorktree ? MainWorktreeLabel : repo.DisplayName;
        NormalToolTip = repo is null ? DefaultToolTip : $"{DefaultToolTip}, {repo.WorktreeRoot}";
        BadgeCount = monitor.OtherBusyCount;
    }

    protected override IReadOnlyList<PickerRow> BuildRows()
    {
        var repo = Workspace.Repo;
        if (repo is null)
        {
            return [];
        }

        var focusedKey = WorkspaceKeys.ForWorktree(repo.WorktreeRoot);
        return monitor.Worktrees.Where(info => !info.IsBare).Select(info => RowFor(info, focusedKey)).ToList();
    }

    protected override async Task ActivateRowAsync(PickerRow row)
    {
        if (!row.IsCurrent)
        {
            await actions.SwitchToAsync(row.Id);
        }
    }

    protected override IReadOnlyList<MenuItemModel> BuildMenu(PickerRow row)
    {
        var info = monitor.Worktrees.FirstOrDefault(candidate => candidate.Path == row.Id);
        return info is null ? [] : WorktreeMenuItems.Build(info, row.IsCurrent, actions);
    }

    protected override Task CreateNewAsync()
    {
        return actions.AddAsync();
    }

    private void OnMonitorChanged(object? sender, EventArgs e)
    {
        ReapplyData();
    }

    private static string BranchText(RepoWorktreeInfo info)
    {
        return info.IsDetached ? DetachedPrefix + info.HeadId.ToShortString(ShortIdLength) : info.BranchName ?? string.Empty;
    }

    private PickerRow RowFor(RepoWorktreeInfo info, string focusedKey)
    {
        var isCurrent = WorkspaceKeys.ForWorktree(info.Path) == focusedKey;
        var activity = monitor.Find(info.Path);
        var branch = BranchText(info);
        return new PickerRow(info.Path, info.IsMain ? MainWorktreeLabel : info.DisplayName)
        {
            FindText = $"{info.DisplayName} {branch}",
            Icon = !info.FolderExists ? SymbolRegular.Warning24 : info.IsMain ? SymbolRegular.FolderOpen24 : SymbolRegular.Folder24,
            Badges = BadgesFor(info, branch, activity),
            IsCurrent = isCurrent,
            IsDisabled = !info.FolderExists,
            ToolTip = ToolTipFor(info, isCurrent, activity),
        };
    }

    private static List<PickerBadge> BadgesFor(RepoWorktreeInfo info, string branch, WorktreeActivity? activity)
    {
        var badges = new List<PickerBadge>();
        if (!info.FolderExists)
        {
            badges.Add(PickerBadge.OfText(MissingText));
            return badges;
        }

        badges.Add(PickerBadge.OfText(branch));
        if (activity is { ChangeCount: > 0 })
        {
            badges.Add(PickerBadge.JoinedText($"{activity.ChangeCount} changed"));
        }

        if (activity is { State: not RepoStateKind.None })
        {
            badges.Add(PickerBadge.JoinedWarning(activity.State.ToString().ToLowerInvariant()));
        }

        if (info.IsLocked)
        {
            badges.Add(PickerBadge.OfIcon(SymbolRegular.LockClosed24, string.Empty));
        }

        return badges;
    }

    private static string ToolTipFor(RepoWorktreeInfo info, bool isCurrent, WorktreeActivity? activity)
    {
        if (!info.FolderExists)
        {
            return $"{info.Path}. The folder is missing; right-click to repair or prune.";
        }

        var action = isCurrent ? "current" : "the window switches to it and returns to where you left off";
        var failure = activity?.Failure is { } message ? $" Status could not be read: {message}" : string.Empty;
        return $"{info.Path}, {action}.{LockText(info)}{failure}";
    }

    private static string LockText(RepoWorktreeInfo info)
    {
        if (!info.IsLocked)
        {
            return string.Empty;
        }

        return string.IsNullOrEmpty(info.LockReason) ? " Locked." : $" Locked: {info.LockReason}.";
    }
}
