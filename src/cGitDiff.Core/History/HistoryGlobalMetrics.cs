namespace cGitDiff.Core.History;

/// <summary>The named sizes of the Global map in world units at 100 % zoom; the canvas scales them with the zoom.</summary>
public static class HistoryGlobalMetrics
{
    public const double ColumnWidth = 26;
    public const double LaneHeight = 40;
    public const double NodeRadius = 5;
    public const double PaddingTop = 38;
    public const double Padding = 28;
    public const double LabelHeight = 18;
    public const double LabelLift = 6;
    public const double LabelInset = 8;
    public const double LabelGap = 8;
    public const double LabelMinZoom = 0.55;

    public const double ZoomMin = 0.25;
    public const double ZoomMax = 3;
    public const double ZoomStep = 1.25;
    public const double FitZoomMax = 1.5;
    public const double FitZoomFloor = 0.0001;

    /// <summary>The lane layout cannot go wider than 64 lanes; a lane idle for longest is cut beyond that.</summary>
    public const int MaxLanes = 64;

    public const int MaxPillsPerLabel = 4;
    public const double PillTextPadding = 16;
    public const double PillIconSize = 11;
    public const double PillIconGap = 4;
    public const double PillIconWidth = PillIconSize + PillIconGap;
    public const double PillGap = 3;
    public const double EstimatedCharWidth = 6.6;

    /// <summary>The widest text one pill reserves room for, so one long branch name cannot widen the map.</summary>
    public const double MaxPillTextWidth = 160;

    public const int UncommittedCap = 999;
    public const string UncommittedSuffix = " uncommitted";
    public const string OverflowCountCap = "99+";

    /// <summary>Edges that span at least this many rows are kept in a list of their own for viewport queries.</summary>
    public const int LongEdgeRows = 2048;

    /// <summary>Below this zoom the map draws merged lane runs instead of single nodes and edges.</summary>
    public const double OverviewBelowZoom = 0.08;

    public const int MaxDrawables = 5000;
    public const double OverviewBucketPixels = 2;
    public const double ChunkScreenPixels = 1024;
    public const double HitRadiusSlack = 3;
}
