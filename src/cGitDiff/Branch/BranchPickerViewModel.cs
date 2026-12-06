using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Picker;
using cGitDiff.Safety;
using cGitDiff.Toasts;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Branch;

/// <summary>The branch picker of the status bar: the button's label and upstream state, and the Locals and Remotes lists.</summary>
public sealed partial class BranchPickerViewModel : PickerViewModel
{
    private const string LocalsKey = "locals";
    private const string RemotesKey = "remotes";
    private const string DefaultLabel = "Branch";
    private static readonly string DefaultToolTip = PaletteShortcuts.ToolTip("Branch", PaletteShortcut.BranchPicker);
    private const string DetachedPrefix = "detached ";
    private const int ShortIdLength = 7;
    private const string RemoteHeadName = "HEAD";
    private const string NoUpstreamText = "Local only, not published";
    private const string GoneSuffix = " (gone)";

    private readonly PickerRefCache refCache;
    private readonly BranchActions actions;
    private readonly ISafetyGuard safety;
    private readonly IReadOnlyList<IMenuRefContributor> contributors;
    private readonly PickerTab localsTab = new(LocalsKey, "Locals") { IsSelected = true };
    private readonly PickerTab remotesTab = new(RemotesKey, "Remotes");
    private string selectedKey = LocalsKey;
    private RepoRefs? refs;

    [ObservableProperty]
    private string label = DefaultLabel;

    [ObservableProperty]
    private bool isHeadProtected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpstream))]
    private string? upstream;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAheadBehind))]
    private string aheadBehind = string.Empty;

    [ObservableProperty]
    private bool showNoUpstream;

    public BranchPickerViewModel(
        PickerCoordinator coordinator,
        IWorkspace workspace,
        IAppModeGate gate,
        IToastService toasts,
        PickerRefCache refCache,
        BranchActions actions,
        ISafetyGuard safety,
        IEnumerable<IMenuRefContributor> contributors)
        : base(coordinator, workspace, gate, toasts)
    {
        this.refCache = refCache;
        this.actions = actions;
        this.safety = safety;
        this.contributors = contributors.ToList();
        Tabs = [localsTab, remotesTab];
        NormalToolTip = DefaultToolTip;
    }

    public bool HasUpstream => Upstream is not null;

    public bool HasAheadBehind => AheadBehind.Length > 0;

    public override string Title => "Branches";

    public override string FilterPlaceholder => "Filter branches";

    public override string AddToolTip => PaletteShortcuts.ToolTip("New branch", PaletteShortcut.NewBranch);

    protected override string EmptyText => selectedKey == RemotesKey ? "No remote branches. Fetch to update." : "No branches yet.";

    protected override RepoChangeFlags ReloadOn => RepoChangeFlags.Refs | RepoChangeFlags.Config;

    /// <summary>Opens the picker on its Remotes list, for the checkout-and-track palette command.</summary>
    public void OpenOnRemotes()
    {
        SelectTabCommand.Execute(remotesTab);
        OpenCommand.Execute(null);
    }

    protected override async Task LoadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        refs = await refCache.RefreshAsync(repo, cancellationToken);
    }

    protected override void ClearData()
    {
        refs = null;
    }

    protected override void UpdateSummary()
    {
        if (refs is null)
        {
            Label = DefaultLabel;
            IsHeadProtected = false;
            Upstream = null;
            AheadBehind = string.Empty;
            ShowNoUpstream = false;
            NormalToolTip = DefaultToolTip;
            return;
        }

        var name = refs.Head.BranchName;
        var head = name is null ? null : refs.Branches.FirstOrDefault(branch => branch.Name == name);
        Label = name ?? DetachedPrefix + refs.Head.Id.ToShortString(ShortIdLength);
        IsHeadProtected = name is not null && safety.IsProtectedBranch(name);
        Upstream = head?.Upstream is { } tracking ? (head.UpstreamGone ? tracking + GoneSuffix : tracking) : null;
        AheadBehind = head is { HasUpstream: true, UpstreamGone: false } ? FormatAheadBehind(head) : string.Empty;
        ShowNoUpstream = head is { HasUpstream: false };
        NormalToolTip = head?.Upstream is { } tracked ? $"{DefaultToolTip}, tracks {tracked}" : DefaultToolTip;
    }

    protected override void OnTabSelected(PickerTab tab)
    {
        selectedKey = tab.Key;
        OnPropertyChanged(nameof(EmptyMessage));
    }

    protected override IReadOnlyList<PickerRow> BuildRows()
    {
        if (refs is null)
        {
            return [];
        }

        return selectedKey == RemotesKey ? BuildRemoteRows(refs) : BuildLocalRows(refs);
    }

    protected override async Task ActivateRowAsync(PickerRow row)
    {
        if (selectedKey == RemotesKey)
        {
            await actions.CheckoutRemoteAsync(row.Id);
            return;
        }

        var branch = refs?.Branches.FirstOrDefault(candidate => candidate.Name == row.Id);
        if (ElsewherePath(branch) is { } path)
        {
            await actions.SwitchToWorktreeAsync(path);
            return;
        }

        if (!row.IsCurrent)
        {
            await actions.CheckoutAsync(row.Id);
        }
    }

    protected override IReadOnlyList<MenuItemModel> BuildMenu(PickerRow row)
    {
        if (Workspace.Repo is not { } repo || refs is null || MenuContextFor(repo, refs, row) is not { } context)
        {
            return [];
        }

        return MenuMerger.Merge(contributors.SelectMany(contributor => contributor.GetItems(context)));
    }

    protected override Task CreateNewAsync()
    {
        return actions.NewBranchAsync(null);
    }

    private static string FormatAheadBehind(LocalBranchInfo head)
    {
        return $"↑{head.Ahead} ↓{head.Behind}";
    }

    private static string LocalToolTip(LocalBranchInfo branch, string? elsewhere)
    {
        var tracking = branch.HasUpstream ? $"Tracks {branch.Upstream}" : NoUpstreamText;
        var detail = elsewhere is null ? tracking : $"{tracking}. Checked out in {elsewhere}, so a click switches the window there.";
        return $"{branch.Name}{Environment.NewLine}{detail}";
    }

    private static PickerRow RemoteRow(RemoteBranchInfo remote, string? local, string? currentName)
    {
        return new PickerRow(remote.Name, remote.Name)
        {
            Icon = SymbolRegular.Cloud24,
            Badges = local is null ? [] : [PickerBadge.OfIcon(SymbolRegular.Branch24, local)],
            IsCurrent = local is not null && local == currentName,
            ToolTip = $"{remote.Name}{Environment.NewLine}{(local is null ? "No local branch yet. A click creates one that tracks it." : $"Tracked by {local}")}",
        };
    }

    private MenuRefContext? MenuContextFor(RepoContext repo, RepoRefs snapshot, PickerRow row)
    {
        if (selectedKey == RemotesKey)
        {
            var remote = snapshot.RemoteBranches.FirstOrDefault(candidate => candidate.Name == row.Id);
            return remote is null ? null : new MenuRefContext(repo, MenuRefKind.RemoteBranch, remote.Name, remote.Id);
        }

        var branch = snapshot.Branches.FirstOrDefault(candidate => candidate.Name == row.Id);
        return branch is null ? null : new MenuRefContext(repo, MenuRefKind.LocalBranch, branch.Name, branch.Id);
    }

    private string? ElsewherePath(LocalBranchInfo? branch)
    {
        var repo = Workspace.Repo;
        if (branch?.WorktreePath is not { } path || repo is null)
        {
            return null;
        }

        var sameWorktree = WorkspaceKeys.ForWorktree(path) == WorkspaceKeys.ForWorktree(repo.WorktreeRoot);
        return sameWorktree ? null : path;
    }

    private List<PickerRow> BuildLocalRows(RepoRefs snapshot)
    {
        var rows = new List<PickerRow>(snapshot.Branches.Count);
        foreach (var branch in snapshot.Branches.OrderBy(candidate => candidate.Name, StringComparer.OrdinalIgnoreCase))
        {
            rows.Add(LocalRow(branch, snapshot.Head.BranchName));
        }

        return rows;
    }

    private PickerRow LocalRow(LocalBranchInfo branch, string? currentName)
    {
        var elsewhere = ElsewherePath(branch);
        var badges = new List<PickerBadge>();
        if (branch.Ahead > 0 || branch.Behind > 0)
        {
            badges.Add(PickerBadge.OfText(FormatAheadBehind(branch)));
        }

        if (safety.IsProtectedBranch(branch.Name))
        {
            badges.Add(PickerBadge.OfIcon(SymbolRegular.LockClosed24, string.Empty));
        }

        if (elsewhere is not null)
        {
            badges.Add(PickerBadge.OfIcon(SymbolRegular.Folder24, Path.GetFileName(Path.TrimEndingDirectorySeparator(elsewhere))));
        }

        return new PickerRow(branch.Name, branch.Name)
        {
            Icon = SymbolRegular.Branch24,
            ShowsUpstreamBadge = branch.HasUpstream,
            Badges = badges,
            IsCurrent = branch.Name == currentName,
            ToolTip = LocalToolTip(branch, elsewhere),
        };
    }

    private List<PickerRow> BuildRemoteRows(RepoRefs snapshot)
    {
        var trackedBy = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var branch in snapshot.Branches.Where(candidate => candidate.Upstream is not null))
        {
            trackedBy.TryAdd(branch.Upstream!, branch.Name);
        }

        var rows = new List<PickerRow>(snapshot.RemoteBranches.Count);
        var remotes = snapshot.RemoteBranches
            .Where(candidate => candidate.BranchName != RemoteHeadName)
            .OrderBy(candidate => candidate.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var remote in remotes)
        {
            trackedBy.TryGetValue(remote.Name, out var local);
            rows.Add(RemoteRow(remote, local, snapshot.Head.BranchName));
        }

        return rows;
    }
}
