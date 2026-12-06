using System.Windows.Input;

namespace cGitDiff.Diff;

/// <summary>Which way a collapsed region opens.</summary>
public enum DiffExpandDirection
{
    /// <summary>Reveals lines just above the hunk that follows the gap.</summary>
    Up,

    /// <summary>Reveals lines just below the hunk that precedes the gap.</summary>
    Down,

    All,
}

/// <summary>The parameter of the expand command: which collapsed region and which way.</summary>
public sealed record DiffExpandRequest(int GapIndex, DiffExpandDirection Direction);

/// <summary>What the overlay shows on a hunk header row; the commands are the view model's, called with HunkIndex as the parameter.</summary>
public sealed record DiffHunkRowItem(
    int HunkIndex,
    string RangeText,
    string ContextText,
    bool ShowStage,
    bool ShowUnstage,
    bool ShowDiscard,
    ICommand StageCommand,
    ICommand UnstageCommand,
    ICommand DiscardCommand);

/// <summary>What the overlay shows on a collapsed-lines row; the three requests are the parameters of ExpandCommand.</summary>
public sealed record DiffGapRowItem(
    int GapIndex,
    string Caption,
    bool CanExpand,
    bool ShowUp,
    bool ShowDown,
    DiffExpandRequest UpRequest,
    DiffExpandRequest DownRequest,
    DiffExpandRequest AllRequest,
    ICommand ExpandCommand)
{
    private const string ExpandHint = " — click to expand";
    private const string Glyph = "⇕ ";

    /// <summary>The text of the row: the number of hidden lines, and the hint to click when clicking can reveal them.</summary>
    public string RowText => Glyph + Caption + (CanExpand ? ExpandHint : string.Empty);
}
