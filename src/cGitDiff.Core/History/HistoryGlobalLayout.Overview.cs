using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace cGitDiff.Core.History;

public sealed partial class HistoryGlobalLayout
{
    private const int HitChannel = 6;
    private const int BisectChannel = 7;
    private const int ChannelCount = 8;
    private const int NoRun = -1;
    private const byte NoKind = 0xFF;
    private const byte ClassKindMask = 0x0F;
    private const byte HitKindBit = 0x10;
    private const byte BisectKindBit = 0x20;

    // The class that wins a cell where several overlap, most important first.
    private static readonly HistoryGlobalNodeClass[] ClassPriority =
    [
        HistoryGlobalNodeClass.Uncommitted,
        HistoryGlobalNodeClass.Stash,
        HistoryGlobalNodeClass.Current,
        HistoryGlobalNodeClass.Default,
        HistoryGlobalNodeClass.Lost,
        HistoryGlobalNodeClass.Other,
    ];

    private static readonly byte[] KindByChannelMask = OverviewGrid.BuildKindTable();

    /// <summary>Fills the draw list with merged lane runs for the world x range, in cells of bucketWidth; never more than MaxDrawables runs.</summary>
    public void QueryOverview(double left, double right, double bucketWidth, HistoryGlobalDrawList result)
    {
        result.Clear();
        gate.EnterReadLock();

        try
        {
            result.IsSearching = isSearching;
            result.IsBisecting = isBisecting;
            result.HighlightVersion = Interlocked.Read(ref highlightVersion);

            if (rowCount == 0)
            {
                return;
            }

            var grid = new OverviewGrid(result, left, right, bucketWidth, lanes.LaneCount);
            MarkRange(left, right, grid);
            grid.Emit(result);
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    private void MarkRange(double left, double right, OverviewGrid grid)
    {
        for (int lane = 0; lane < lanes.LaneCount; lane++)
        {
            LaneSpans spans = laneSpans[lane];

            for (int i = spans.FirstAtMost(right); i < spans.Count && spans.High[i] >= left; i++)
            {
                grid.Mark(lane, spans.Class[i], spans.Low[i], spans.High[i]);
            }
        }

        foreach (PendingEdge pending in pendingEdges.Values)
        {
            MarkPending(pending, grid);
        }

        for (int i = 0; isSearching && i < hitRows.Length; i++)
        {
            int row = hitRows[i];
            grid.Mark(nodeLane[row], HitChannel, columnX[row], columnX[row]);
        }

        if (isBisecting)
        {
            bisectSet.ForEach(row => grid.Mark(nodeLane[row], BisectChannel, columnX[row], columnX[row]));
        }
    }

    private void MarkPending(PendingEdge pending, OverviewGrid grid)
    {
        int child = pending.Child;

        if (IsHidden(child))
        {
            return;
        }

        var childClass = (HistoryGlobalNodeClass)rowClass[child];
        var edgeClass = EdgeClassBetween(childClass, HistoryGlobalNodeClass.Other);
        grid.Mark(slotLane[pending.Slot], (int)edgeClass, columnX[rowCount - 1], columnX[child]);
    }

    /// <summary>A grid of bucket by lane cells with eight channels each, filled through difference arrays.</summary>
    private sealed class OverviewGrid
    {
        private readonly double left;
        private readonly double right;
        private readonly double bucketWidth;
        private readonly double inverseWidth;
        private readonly int buckets;
        private readonly int laneCount;
        private readonly int bucketStride;
        private readonly int[] counts;

        public OverviewGrid(HistoryGlobalDrawList scratch, double left, double right, double bucketWidth, int laneCount)
        {
            this.left = left;
            this.bucketWidth = bucketWidth;
            this.laneCount = laneCount;
            inverseWidth = 1 / bucketWidth;
            buckets = Math.Max(1, (int)Math.Ceiling((right - left) / bucketWidth));
            this.right = left + (buckets * bucketWidth);
            bucketStride = laneCount * ChannelCount;
            int size = (buckets + 1) * bucketStride;

            if (scratch.OverviewCounts.Length < size)
            {
                scratch.OverviewCounts = new int[size];
            }
            else
            {
                Array.Clear(scratch.OverviewCounts, 0, size);
            }

            counts = scratch.OverviewCounts;
        }

        /// <summary>Counts a stretch of one lane between two world x values, both ends included.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Mark(int lane, int channel, double xa, double xb)
        {
            double low = xa < xb ? xa : xb;
            double high = xa < xb ? xb : xa;

            if (high < left || low >= right)
            {
                return;
            }

            int first = Math.Max(0, (int)((low - left) * inverseWidth));
            int last = Math.Min(buckets - 1, (int)((high - left) * inverseWidth));
            int cell = (lane * ChannelCount) + channel;
            counts[(first * bucketStride) + cell]++;
            counts[((last + 1) * bucketStride) + cell]--;
        }

        public void Emit(HistoryGlobalDrawList result)
        {
            AccumulateRunning();
            int group = 1;

            do
            {
                result.ClearRuns();
                EmitRuns(result, group);
                group *= 2;
            }
            while (result.Runs.Length > HistoryGlobalMetrics.MaxDrawables && group <= buckets);
        }

        private void AccumulateRunning()
        {
            for (int bucket = 1; bucket < buckets; bucket++)
            {
                ReadOnlySpan<int> previous = counts.AsSpan((bucket - 1) * bucketStride, bucketStride);
                Span<int> current = counts.AsSpan(bucket * bucketStride, bucketStride);
                int cell = 0;

                for (; cell <= current.Length - Vector<int>.Count; cell += Vector<int>.Count)
                {
                    (new Vector<int>(current[cell..]) + new Vector<int>(previous[cell..])).CopyTo(current[cell..]);
                }

                for (; cell < current.Length; cell++)
                {
                    current[cell] += previous[cell];
                }
            }
        }

        private void EmitRuns(HistoryGlobalDrawList result, int group)
        {
            Span<int> runStart = stackalloc int[laneCount];
            Span<int> runEnd = stackalloc int[laneCount];
            Span<byte> runKind = stackalloc byte[laneCount];
            runStart.Fill(NoRun);

            for (int bucket = 0; bucket < buckets; bucket += group)
            {
                int end = Math.Min(bucket + group, buckets);

                for (int lane = 0; lane < laneCount; lane++)
                {
                    byte kind = KindOfCell(lane, bucket, end);

                    if (kind != NoKind && runStart[lane] >= 0 && kind == runKind[lane] && runEnd[lane] == bucket)
                    {
                        runEnd[lane] = end;
                        continue;
                    }

                    FlushRun(result, lane, runStart[lane], runEnd[lane], runKind[lane]);
                    runStart[lane] = kind == NoKind ? NoRun : bucket;
                    runEnd[lane] = end;
                    runKind[lane] = kind;
                }
            }

            for (int lane = 0; lane < laneCount; lane++)
            {
                FlushRun(result, lane, runStart[lane], runEnd[lane], runKind[lane]);
            }
        }

        private void FlushRun(HistoryGlobalDrawList result, int lane, int start, int end, byte kind)
        {
            if (start < 0)
            {
                return;
            }

            var flags = HistoryGlobalNodeFlags.None;

            if ((kind & HitKindBit) != 0)
            {
                flags |= HistoryGlobalNodeFlags.Hit;
            }

            if ((kind & BisectKindBit) != 0)
            {
                flags |= HistoryGlobalNodeFlags.InBisect;
            }

            var nodeClass = (HistoryGlobalNodeClass)(kind & ClassKindMask);
            result.Add(new HistoryGlobalRunDraw(left + (start * bucketWidth), left + (end * bucketWidth), LaneY(lane), nodeClass, flags));
        }

        /// <summary>Folds the channels of a group of buckets into one byte: the winning class in the low bits, hit and bisect above.</summary>
        private byte KindOfCell(int lane, int from, int to)
        {
            uint present = 0;

            for (int bucket = from; bucket < to; bucket++)
            {
                Vector256<int> channels = Vector256.LoadUnsafe(ref counts[(bucket * bucketStride) + (lane * ChannelCount)]);
                present |= Vector256.GreaterThan(channels, Vector256<int>.Zero).ExtractMostSignificantBits();
            }

            return KindByChannelMask[present];
        }

        internal static byte[] BuildKindTable()
        {
            var table = new byte[1 << ChannelCount];

            for (int mask = 0; mask < table.Length; mask++)
            {
                table[mask] = NoKind;

                foreach (HistoryGlobalNodeClass candidate in ClassPriority)
                {
                    if ((mask & (1 << (int)candidate)) != 0)
                    {
                        int hit = (mask & (1 << HitChannel)) != 0 ? HitKindBit : 0;
                        int bisect = (mask & (1 << BisectChannel)) != 0 ? BisectKindBit : 0;
                        table[mask] = (byte)((int)candidate | hit | bisect);
                        break;
                    }
                }
            }

            return table;
        }
    }
}
