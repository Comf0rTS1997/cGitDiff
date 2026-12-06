using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

/// <summary>Incremental lane assignment over a commit store: rows are appended in store order and never recomputed.</summary>
public sealed partial class HistoryGraphLayout
{
    private const int InitialRows = 1024;
    private const int InitialSegmentsPerRow = 6;
    private const int GrowthFactor = 2;
    private const byte MergeFlag = 1;

    private int rowCount;
    private int segmentCount;
    private int laneCount = 1;
    private int[] rowStart = new int[InitialRows + 1];
    private HistoryGraphSegment[] segments = new HistoryGraphSegment[InitialRows * InitialSegmentsPerRow];
    private ushort[] nodeLanes = new ushort[InitialRows];
    private byte[] nodeColours = new byte[InitialRows];
    private byte[] rowFlags = new byte[InitialRows];

    public HistoryGraphLayout(HistoryGraphLayoutOptions options)
    {
        if (options.MaxLanes is < HistoryGraphLayoutOptions.MinLanes or > HistoryGraphLayoutOptions.AbsoluteMaxLanes)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.MaxLanes, "MaxLanes is out of range.");
        }

        Options = options;
        maxLanes = options.MaxLanes;
        allLanesMask = maxLanes == HistoryGraphLayoutOptions.AbsoluteMaxLanes ? ulong.MaxValue : (1UL << maxLanes) - 1;
        laneExpected = new GitObjectId[maxLanes];
        laneLastNodeRow = new int[maxLanes];
    }

    public HistoryGraphLayoutOptions Options { get; }

    /// <summary>The number of rows laid out; row n belongs to the commit at store index n.</summary>
    public int RowCount => rowCount;

    /// <summary>The widest number of lanes any row used so far.</summary>
    public int LaneCount => laneCount;

    /// <summary>How many times a long idle lane was cut to keep the width in check.</summary>
    public int CutLaneCount { get; private set; }

    /// <summary>The lane of each commit's node, indexed by commit index; valid until the layout is extended.</summary>
    public ReadOnlySpan<ushort> NodeLanes => nodeLanes.AsSpan(0, rowCount);

    /// <summary>The colour index of each commit's node, indexed by commit index; valid until the layout is extended.</summary>
    public ReadOnlySpan<byte> NodeColours => nodeColours.AsSpan(0, rowCount);

    /// <summary>Lays out the commits the store gained since the last call, in O(new commits x lanes).</summary>
    public void Extend(HistoryCommitStore store)
    {
        EnsureRowCapacity(store.Count);

        for (int index = rowCount; index < store.Count; index++)
        {
            if (Options.Mode == HistoryGraphLayoutMode.Flat)
            {
                AddFlatRow(store.ParentCountOf(index) > 1);
                continue;
            }

            LayoutRow(store, index);
        }
    }

    public HistoryGraphRow GetRow(int row)
    {
        if ((uint)row >= (uint)rowCount)
        {
            throw new ArgumentOutOfRangeException(nameof(row), row, $"The layout holds {rowCount} rows.");
        }

        ReadOnlySpan<HistoryGraphSegment> rowSegments = segments.AsSpan(rowStart[row], rowStart[row + 1] - rowStart[row]);
        return new HistoryGraphRow(row, nodeLanes[row], nodeColours[row], (rowFlags[row] & MergeFlag) != 0, rowSegments);
    }

    private void AddFlatRow(bool isMerge)
    {
        nodeLanes[rowCount] = 0;
        nodeColours[rowCount] = 0;
        FinishRow(isMerge);
    }

    private void FinishRow(bool isMerge)
    {
        rowFlags[rowCount] = isMerge ? MergeFlag : (byte)0;
        rowCount++;
        rowStart[rowCount] = segmentCount;
    }

    private void AddSegment(int from, int to, HistoryGraphSegmentKind kind, int colourLane)
    {
        if (segmentCount == segments.Length)
        {
            Array.Resize(ref segments, segments.Length * GrowthFactor);
        }

        byte colour = (byte)(colourLane % HistoryGraphLayoutOptions.LaneColourCount);
        segments[segmentCount++] = new HistoryGraphSegment((ushort)from, (ushort)to, kind, colour);
    }

    private void EnsureRowCapacity(int rows)
    {
        if (rows <= nodeLanes.Length)
        {
            return;
        }

        int capacity = Math.Max(nodeLanes.Length * GrowthFactor, rows);
        Array.Resize(ref nodeLanes, capacity);
        Array.Resize(ref nodeColours, capacity);
        Array.Resize(ref rowFlags, capacity);
        Array.Resize(ref rowStart, capacity + 1);
    }
}
