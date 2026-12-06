namespace cGitDiff.Core.History;

public sealed partial class HistoryGlobalLayout
{
    /// <summary>The overview runs of the revealed rows only, without the search marks a replay hides.</summary>
    public void QueryOverview(double left, double right, double bucketWidth, HistoryGlobalRevealFilter reveal, HistoryGlobalDrawList result)
    {
        QueryOverview(left, right, bucketWidth, reveal, new HistoryGlobalOverviewAccumulator(), result);
    }

    /// <summary>Like the replay overview query, but the accumulator keeps the counts between frames.</summary>
    public void QueryOverview(double left, double right, double bucketWidth, HistoryGlobalRevealFilter reveal, HistoryGlobalOverviewAccumulator accumulator, HistoryGlobalDrawList result)
    {
        if (!reveal.IsActive)
        {
            QueryOverview(left, right, bucketWidth, result);
            return;
        }

        result.Clear();
        accumulator.LastRowsTouched = 0;
        gate.EnterReadLock();

        try
        {
            result.IsSearching = false;
            result.IsBisecting = isBisecting;
            result.HighlightVersion = Interlocked.Read(ref highlightVersion);

            if (rowCount == 0)
            {
                return;
            }

            AccumulateOverview(left, right, bucketWidth, reveal, accumulator);
            var grid = new OverviewGrid(result, left, right, bucketWidth, lanes.LaneCount);
            Array.Copy(accumulator.Counts, result.OverviewCounts, accumulator.Counts.Length);
            grid.Emit(result);
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    /// <summary>The lowest and highest rank of the rows an overview chunk can show.</summary>
    public (int Min, int Max) OverviewRankBounds(double left, double right, HistoryGlobalReplayPlan plan)
    {
        gate.EnterReadLock();

        try
        {
            int min = int.MaxValue;
            int max = int.MinValue;

            if (rowCount > 0)
            {
                ForEachRowOfOverview(left, right, row =>
                {
                    int rank = plan.RankOf(row);

                    if (rank != HistoryGlobalReplayPlan.NotInPlan)
                    {
                        min = Math.Min(min, rank);
                        max = Math.Max(max, rank);
                    }
                });
            }

            return (min, max);
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    /// <summary>Brings the counts up to the reveal, marking only the new ranks on a forward step.</summary>
    private void AccumulateOverview(double left, double right, double bucketWidth, HistoryGlobalRevealFilter reveal, HistoryGlobalOverviewAccumulator accumulator)
    {
        HistoryGlobalReplayPlan plan = reveal.Plan!;
        int count = Math.Min(reveal.EdgeCount, plan.Count);
        (int first, int last) = RowRange(left, right);
        int rowsOfRange = Math.Max(0, last - first + 1) + HistoryGlobalMetrics.LongEdgeRows;
        bool isForwardStep = accumulator.Matches(plan, left, right, bucketWidth, lanes.LaneCount) && count >= accumulator.Marked && count - accumulator.Marked <= rowsOfRange;

        if (isForwardStep)
        {
            for (int rank = accumulator.Marked; rank < count; rank++)
            {
                MarkRevealedRow(plan.RowAt(rank), accumulator);
            }
        }
        else
        {
            accumulator.Reset(plan, left, right, bucketWidth, lanes.LaneCount, ChannelCount);
            ForEachRowOfOverview(left, right, row =>
            {
                if (reveal.ShowsRow(row))
                {
                    MarkRevealedRow(row, accumulator);
                }
            });
        }

        accumulator.Marked = count;
    }

    /// <summary>Visits every shown row whose node or edge can reach the range.</summary>
    private void ForEachRowOfOverview(double left, double right, Action<int> visit)
    {
        (int first, int last) = RowRange(left, right);
        int windowStart = Math.Max(0, first - HistoryGlobalMetrics.LongEdgeRows);
        int end = Math.Min(rowCount - 1, Math.Max(last, first - 1));

        for (int row = windowStart; row <= end; row++)
        {
            if (!IsHidden(row))
            {
                visit(row);
            }
        }

        foreach (LongEdge edge in longEdges)
        {
            if (edge.Child < windowStart && edge.Parent >= first && !IsHidden(edge.Child))
            {
                visit(edge.Child);
            }
        }

        foreach (PendingEdge pending in pendingEdges.Values)
        {
            if (pending.Child < windowStart && !IsHidden(pending.Child))
            {
                visit(pending.Child);
            }
        }
    }

    /// <summary>Counts the lane stretches of one revealed row, as the merged spans would.</summary>
    private void MarkRevealedRow(int row, HistoryGlobalOverviewAccumulator accumulator)
    {
        if (IsHidden(row))
        {
            return;
        }

        accumulator.LastRowsTouched++;
        double x = columnX[row];
        var childClass = (HistoryGlobalNodeClass)rowClass[row];
        bool lineStartsHere = slotStart[row + 1] > slotStart[row] && slotLane[slotStart[row]] == nodeLane[row];

        if (!lineStartsHere)
        {
            CountMark(accumulator, nodeLane[row], rowClass[row], x, x);
        }

        if (isBisecting && bisectSet[row])
        {
            CountMark(accumulator, nodeLane[row], BisectChannel, x, x);
        }

        for (int slot = slotStart[row]; slot < slotStart[row + 1]; slot++)
        {
            MarkEdgeOfSlot(accumulator, childClass, slot, x);
        }
    }

    private void MarkEdgeOfSlot(HistoryGlobalOverviewAccumulator accumulator, HistoryGlobalNodeClass childClass, int slot, double x)
    {
        ushort lane = slotLane[slot];
        int parent = slotParent[slot];

        if (lane == NoLane)
        {
            return;
        }

        if (parent >= 0)
        {
            var edgeClass = EdgeClassBetween(childClass, (HistoryGlobalNodeClass)rowClass[parent]);
            CountMark(accumulator, lane, (int)edgeClass, columnX[parent], x);
            return;
        }

        if (pendingEdges.ContainsKey(slot))
        {
            var edgeClass = EdgeClassBetween(childClass, HistoryGlobalNodeClass.Other);
            CountMark(accumulator, lane, (int)edgeClass, columnX[rowCount - 1], x);
        }
    }

    /// <summary>Counts one lane stretch in the accumulator, as OverviewGrid does for the plain query.</summary>
    private static void CountMark(HistoryGlobalOverviewAccumulator accumulator, int lane, int channel, double xa, double xb)
    {
        double low = xa < xb ? xa : xb;
        double high = xa < xb ? xb : xa;

        if (high < accumulator.Left || low >= accumulator.GridRight)
        {
            return;
        }

        int first = Math.Max(0, (int)((low - accumulator.Left) * accumulator.InverseWidth));
        int last = Math.Min(accumulator.Buckets - 1, (int)((high - accumulator.Left) * accumulator.InverseWidth));
        int cell = (lane * ChannelCount) + channel;
        accumulator.Counts[(first * accumulator.Stride) + cell]++;
        accumulator.Counts[((last + 1) * accumulator.Stride) + cell]--;
    }
}
