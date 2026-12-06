namespace cGitDiff.Core.History;

/// <summary>Whether the layout draws lanes or just stacks the commits in one column, as a filtered list needs.</summary>
public enum HistoryGraphLayoutMode
{
    Lanes,
    Flat,
}

/// <summary>Limits of the lane layout; MaxLanes caps the width by cutting the lane that has been idle the longest.</summary>
public sealed record HistoryGraphLayoutOptions
{
    public const int LaneColourCount = 8;
    public const int AbsoluteMaxLanes = 64;
    public const int MinLanes = 4;
    public const int DefaultMaxLanes = 32;

    public static HistoryGraphLayoutOptions Default { get; } = new();

    public HistoryGraphLayoutMode Mode { get; init; } = HistoryGraphLayoutMode.Lanes;

    public int MaxLanes { get; init; } = DefaultMaxLanes;
}
