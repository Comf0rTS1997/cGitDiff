using cGitDiff.Palette;
namespace cGitDiff.Changes;

/// <summary>The header row of a group, with its title and the number of files in it.</summary>
public sealed class ChangesGroupHeaderItem : ChangesListItem
{
    private const string ConflictsTitle = "Conflicts";
    private const string StagedTitle = "Staged";
    private const string UnstagedTitle = "Unstaged";
    private const string StageAllText = "Stage all";
    private const string UnstageAllText = "Unstage all";
    private static readonly string StageAllToolTip = PaletteShortcuts.ToolTip("Stage all", PaletteShortcut.StageAll);
    private const string UnstageAllToolTip = "Unstage all";
    private const string StagedMenuToolTip = "More staged actions";
    private const string UnstagedMenuToolTip = "More unstaged actions";

    public ChangesGroupHeaderItem(ChangesGroupKind kind, int count, bool isFirst)
    {
        Kind = kind;
        Count = count;
        IsFirst = isFirst;
    }

    /// <summary>The topmost group has no rule above it; every later group is set off by one.</summary>
    public bool IsFirst { get; }

    public string MenuToolTip => Kind == ChangesGroupKind.Staged ? StagedMenuToolTip : UnstagedMenuToolTip;

    public ChangesGroupKind Kind { get; }

    public override bool IsRow => false;

    public override string RowKey => "H|" + Kind;

    public override bool HasSameContent(ChangesListItem other)
    {
        return other is ChangesGroupHeaderItem header && header.Count == Count && header.IsFirst == IsFirst;
    }

    public int Count { get; }

    public string Title => Kind switch
    {
        ChangesGroupKind.Conflicts => ConflictsTitle,
        ChangesGroupKind.Staged => StagedTitle,
        _ => UnstagedTitle,
    };

    public string Caption => $"{Title} ({Count})";

    public bool IsConflicts => Kind == ChangesGroupKind.Conflicts;

    public bool HasMenu => Kind != ChangesGroupKind.Conflicts;

    public bool ShowsStageAll => Kind == ChangesGroupKind.Unstaged && Count > 0;

    public bool ShowsUnstageAll => Kind == ChangesGroupKind.Staged && Count > 0;

    public string BulkButtonText => Kind == ChangesGroupKind.Staged ? UnstageAllText : StageAllText;

    public string BulkButtonToolTip => Kind == ChangesGroupKind.Staged ? UnstageAllToolTip : StageAllToolTip;
}
