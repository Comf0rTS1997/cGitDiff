using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.AppModes;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Menus;
using cGitDiff.Picker;
using cGitDiff.Toasts;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Stash;

/// <summary>The stash picker of the status bar: the count on its button, and one row per stash of the repository.</summary>
public sealed partial class StashPickerViewModel : PickerViewModel
{
    private const int ToolTipFileLimit = 8;
    private const string DetachedBranchText = "detached HEAD";

    private readonly IStashService stashes;
    private readonly StashActions actions;
    private readonly TimeProvider time;
    private readonly Dictionary<GitObjectId, string> toolTipFiles = [];
    private IReadOnlyList<StashEntry> entries = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStashes))]
    private int count;

    public StashPickerViewModel(
        PickerCoordinator coordinator,
        IWorkspace workspace,
        IAppModeGate gate,
        IToastService toasts,
        IStashService stashes,
        StashActions actions,
        TimeProvider time)
        : base(coordinator, workspace, gate, toasts)
    {
        this.stashes = stashes;
        this.actions = actions;
        this.time = time;
        NormalToolTip = "Stashes";
    }

    public override string Title => "Stashes";

    public override string FilterPlaceholder => "Filter stashes";

    public override bool HasAdd => false;

    public bool HasStashes => Count > 0;

    protected override string EmptyText => "No stashes. Commit ▾ › Stash all parks your changes.";

    /// <summary>Pops the newest stash, for the palette command.</summary>
    public async Task PopLatestAsync()
    {
        if (entries.Count > 0)
        {
            await actions.PopAsync(entries[0]);
        }
    }

    protected override async Task LoadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        entries = await stashes.ListAsync(repo, cancellationToken);
        toolTipFiles.Clear();
    }

    protected override void ClearData()
    {
        entries = [];
    }

    protected override void UpdateSummary()
    {
        Count = entries.Count;
        NormalToolTip = HasStashes ? $"Stashes ({Count}), shared by every worktree" : "Stashes: none";
    }

    protected override IReadOnlyList<PickerRow> BuildRows()
    {
        var now = time.GetUtcNow();
        return entries.Select(entry => RowFor(entry, now)).ToList();
    }

    protected override async Task ActivateRowAsync(PickerRow row)
    {
        if (EntryOf(row) is { } entry)
        {
            await actions.PopAsync(entry);
        }
    }

    protected override IReadOnlyList<MenuItemModel> BuildMenu(PickerRow row)
    {
        return EntryOf(row) is { } entry ? StashMenuItems.Build(entry, actions) : [];
    }

    protected override async Task LoadToolTipAsync(PickerItem item)
    {
        if (EntryOf(item.Row) is not { } entry || Workspace.Repo is not { } repo)
        {
            return;
        }

        if (!toolTipFiles.TryGetValue(entry.Id, out var list))
        {
            var files = await stashes.GetFilesAsync(repo, entry.Id, CancellationToken.None);
            list = FormatFiles(files.Select(file => file.Path).ToList());
            toolTipFiles[entry.Id] = list;
        }

        item.ToolTip = $"{item.Row.ToolTip}{Environment.NewLine}{list}";
    }

    private static string FormatFiles(IReadOnlyList<string> paths)
    {
        var shown = string.Join(Environment.NewLine, paths.Take(ToolTipFileLimit));
        var more = paths.Count - ToolTipFileLimit;
        return more > 0 ? $"{shown}{Environment.NewLine}… {more} more" : shown;
    }

    private StashEntry? EntryOf(PickerRow row)
    {
        return entries.FirstOrDefault(entry => entry.Index.ToString() == row.Id);
    }

    private PickerRow RowFor(StashEntry entry, DateTimeOffset now)
    {
        var branch = entry.Branch ?? DetachedBranchText;
        return new PickerRow(entry.Index.ToString(), entry.Message)
        {
            FindText = branch,
            Icon = SymbolRegular.Archive24,
            Badges = [PickerBadge.OfText($"{branch} · {StashAge.Format(entry.Time, now)}")],
            ToolTip = $"{entry.Message}{Environment.NewLine}stash@{{{entry.Index}}}, a click pops it",
        };
    }
}
