namespace cGitDiff.Core.History;

/// <summary>A view of one laid-out row, valid until the layout is extended; reading it allocates nothing.</summary>
public readonly ref struct HistoryGraphRow
{
    public HistoryGraphRow(int row, ushort nodeLane, byte nodeColour, bool isMerge, ReadOnlySpan<HistoryGraphSegment> segments)
    {
        Row = row;
        NodeLane = nodeLane;
        NodeColour = nodeColour;
        IsMerge = isMerge;
        Segments = segments;
    }

    public int Row { get; }

    public ushort NodeLane { get; }

    public byte NodeColour { get; }

    public bool IsMerge { get; }

    public ReadOnlySpan<HistoryGraphSegment> Segments { get; }
}
