using System.Windows.Input;
using cGitDiff.Core.Diff;

namespace cGitDiff.Diff;

/// <summary>The kind of change a ruler mark stands for.</summary>
public enum DiffRulerKind
{
    Added,
    Removed,
    Modified,
}

/// <summary>A run of changed rows for the overview ruler.</summary>
public readonly record struct DiffRulerMark(int Row, int Length, DiffRulerKind Kind);

/// <summary>What a built document needs from its view model: which buttons exist and the commands behind them.</summary>
public sealed record DiffRowActions(bool ShowStage, bool ShowUnstage, bool ShowDiscard, ICommand Stage, ICommand Unstage, ICommand Discard, ICommand Expand);

/// <summary>Everything the builder needs to lay a file diff out.</summary>
public sealed record DiffDocumentInputs(
    DiffFile File,
    DiffViewMode Mode,
    DiffExpansion Expansion,
    string[]? NewSideLines,
    int? TotalNewLines,
    bool CanExpand,
    DiffRowActions Actions);

/// <summary>A file diff laid out as one pane (inline) or two panes (split) of equally many rows, plus what the overlay and the ruler need.</summary>
public sealed class DiffDocumentModel
{
    public DiffDocumentModel(
        DiffViewMode mode,
        DiffPaneModel primary,
        DiffPaneModel? secondary,
        IReadOnlyDictionary<int, object> rowItems,
        IReadOnlyList<DiffRulerMark> marks,
        DiffGap[] gaps)
    {
        Mode = mode;
        Primary = primary;
        Secondary = secondary;
        RowItems = rowItems;
        Marks = marks;
        Gaps = gaps;
    }

    public DiffViewMode Mode { get; }

    /// <summary>The only pane when inline, the old side (left) when split.</summary>
    public DiffPaneModel Primary { get; }

    /// <summary>The new side (right) when split, otherwise null.</summary>
    public DiffPaneModel? Secondary { get; }

    /// <summary>The hunk and collapsed-region items by row index, for the overlay.</summary>
    public IReadOnlyDictionary<int, object> RowItems { get; }

    public IReadOnlyList<DiffRulerMark> Marks { get; }

    public DiffGap[] Gaps { get; }

    public int RowCount => Primary.Rows.Length;

    public bool IsSplit => Secondary is not null;
}
