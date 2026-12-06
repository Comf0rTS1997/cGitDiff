namespace cGitDiff.Core.History;

public sealed partial class HistoryGlobalLayout
{
    private const int InitialSpans = 16;
    private const double SpanTouchTolerance = 0.001;

    private readonly LaneSpans[] laneSpans = CreateLaneSpans();

    /// <summary>The stretches of one lane in descending x order; edges that follow each other with the same class are merged into one.</summary>
    private sealed class LaneSpans
    {
        public double[] Low = new double[InitialSpans];
        public double[] High = new double[InitialSpans];
        public byte[] Class = new byte[InitialSpans];
        public int Count;

        public void Clear()
        {
            Count = 0;
        }

        public void Add(double low, double high, byte spanClass)
        {
            if (Count > 0 && Class[Count - 1] == spanClass && high >= Low[Count - 1] - SpanTouchTolerance)
            {
                Low[Count - 1] = Math.Min(Low[Count - 1], low);
                High[Count - 1] = Math.Max(High[Count - 1], high);
                return;
            }

            if (Count == Low.Length)
            {
                Array.Resize(ref Low, Count * GrowthFactor);
                Array.Resize(ref High, Count * GrowthFactor);
                Array.Resize(ref Class, Count * GrowthFactor);
            }

            Low[Count] = low;
            High[Count] = high;
            Class[Count] = spanClass;
            Count++;
        }

        /// <summary>The first span whose low end is not right of the value.</summary>
        public int FirstAtMost(double value)
        {
            int low = 0;
            int high = Count;

            while (low < high)
            {
                int middle = (low + high) >>> 1;

                if (Low[middle] <= value)
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }

            return low;
        }
    }

    private static LaneSpans[] CreateLaneSpans()
    {
        var spans = new LaneSpans[HistoryGlobalMetrics.MaxLanes];

        for (int lane = 0; lane < spans.Length; lane++)
        {
            spans[lane] = new LaneSpans();
        }

        return spans;
    }

    /// <summary>Adds the edges that end at this row, and the node itself when no line starts at it; rows must come in ascending order.</summary>
    private void AddSpansFor(int row)
    {
        double x = columnX[row];

        foreach (int child in store.ChildrenOf(row))
        {
            if (child >= row || IsHidden(child))
            {
                continue;
            }

            ReadOnlySpan<int> parents = store.ParentsOf(child);

            for (int k = 0; k < parents.Length; k++)
            {
                ushort lane = slotLane[slotStart[child] + k];

                if (parents[k] == row && lane != NoLane)
                {
                    byte spanClass = (byte)EdgeClassBetween((HistoryGlobalNodeClass)rowClass[child], (HistoryGlobalNodeClass)rowClass[row]);
                    laneSpans[lane].Add(x, columnX[child], spanClass);
                }
            }
        }

        bool lineStartsHere = slotStart[row + 1] > slotStart[row] && slotLane[slotStart[row]] == nodeLane[row];

        if (!lineStartsHere && !IsHidden(row))
        {
            laneSpans[nodeLane[row]].Add(x, x, rowClass[row]);
        }
    }

    private void RebuildSpans()
    {
        foreach (LaneSpans spans in laneSpans)
        {
            spans.Clear();
        }

        for (int row = 0; row < rowCount; row++)
        {
            AddSpansFor(row);
        }
    }
}
