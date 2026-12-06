namespace cGitDiff.Core.History;

public sealed partial class HistoryGlobalLayout
{
    /// <summary>Fills the draw list with the nodes, edges and labels that touch the world x range, using no per-row allocation.</summary>
    public void QueryDetailed(double left, double right, bool withLabels, HistoryGlobalDrawList result)
    {
        QueryDetailed(left, right, withLabels, HistoryGlobalRevealFilter.All, result);
    }

    /// <summary>Like the plain query, but a replay frame leaves out what is not revealed yet and the search highlight, which a replay hides.</summary>
    public void QueryDetailed(double left, double right, bool withLabels, HistoryGlobalRevealFilter reveal, HistoryGlobalDrawList result)
    {
        result.Clear();
        gate.EnterReadLock();

        try
        {
            result.IsSearching = isSearching && !reveal.IsActive;
            result.IsBisecting = isBisecting;
            result.HighlightVersion = Interlocked.Read(ref highlightVersion);

            if (rowCount == 0)
            {
                return;
            }

            (int first, int last) = RowRange(left, right);
            AddNodes(first, last, reveal, result);
            AddEdges(first, last, reveal, result);

            if (withLabels)
            {
                AddLabels(left, right, reveal, result);
            }
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    /// <summary>The position, class and head mark of one node, read without describing the commit; false when no node is drawn for the row.</summary>
    public bool TryGetNodeLook(int row, out double x, out double y, out HistoryGlobalNodeClass nodeClass, out bool isHead)
    {
        gate.EnterReadLock();

        try
        {
            if ((uint)row >= (uint)rowCount || IsHidden(row))
            {
                x = 0;
                y = 0;
                nodeClass = HistoryGlobalNodeClass.Default;
                isHead = false;
                return false;
            }

            x = columnX[row];
            y = LaneY(nodeLane[row]);
            nodeClass = ClassOf(row);
            isHead = row == headRow;
            return true;
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    /// <summary>The first and last row whose column lies within a column and a node radius of the range.</summary>
    private (int First, int Last) RowRange(double left, double right)
    {
        double pad = HistoryGlobalMetrics.ColumnWidth + HistoryGlobalMetrics.NodeRadius;
        return (FirstRowAtMost(right + pad), FirstRowBelow(left - pad) - 1);
    }

    private int FirstRowAtMost(double value)
    {
        int low = 0;
        int high = rowCount;

        while (low < high)
        {
            int middle = (low + high) >>> 1;

            if (columnX[middle] <= value)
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

    private int FirstRowBelow(double value)
    {
        int low = 0;
        int high = rowCount;

        while (low < high)
        {
            int middle = (low + high) >>> 1;

            if (columnX[middle] < value)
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

    private void AddNodes(int first, int last, HistoryGlobalRevealFilter reveal, HistoryGlobalDrawList result)
    {
        for (int row = first; row <= last; row++)
        {
            if (IsHidden(row) || !reveal.ShowsNode(row))
            {
                continue;
            }

            HistoryGlobalNodeFlags flags = reveal.IsActive ? FlagsOf(row) & ~HistoryGlobalNodeFlags.Hit : FlagsOf(row);
            result.Add(new HistoryGlobalNodeDraw(row, columnX[row], LaneY(nodeLane[row]), ClassOf(row), flags));
        }
    }

    private void AddEdges(int first, int last, HistoryGlobalRevealFilter reveal, HistoryGlobalDrawList result)
    {
        for (int row = first; row <= last; row++)
        {
            AddEdgesOfRow(row, reveal, result);
        }

        AddEdgesEnteringFrom(first, reveal, result);
    }

    private void AddEdgesOfRow(int row, HistoryGlobalRevealFilter reveal, HistoryGlobalDrawList result)
    {
        if (IsHidden(row) || !reveal.ShowsRow(row))
        {
            return;
        }

        double x = columnX[row];
        double y = LaneY(nodeLane[row]);

        for (int slot = slotStart[row]; slot < slotStart[row + 1]; slot++)
        {
            ushort lane = slotLane[slot];
            int parent = slotParent[slot];

            if (lane == NoLane || (parent < 0 && isComplete))
            {
                result.Add(new HistoryGlobalEdgeDraw(x, y, x - HistoryGlobalMetrics.ColumnWidth, y, double.NaN, EdgeClassOf(row, parent), row));
                continue;
            }

            result.Add(EdgeOf(row, parent, lane));
        }
    }

    private HistoryGlobalEdgeDraw EdgeOf(int child, int parent, ushort lane)
    {
        double travelY = LaneY(lane);
        double parentX = parent >= 0 ? columnX[parent] : columnX[rowCount - 1];
        double parentY = parent >= 0 ? LaneY(nodeLane[parent]) : travelY;
        return new HistoryGlobalEdgeDraw(columnX[child], LaneY(nodeLane[child]), parentX, parentY, travelY, EdgeClassOf(child, parent), child);
    }

    /// <summary>Edges whose child is newer than the range but whose parent is inside it or beyond it.</summary>
    private void AddEdgesEnteringFrom(int first, HistoryGlobalRevealFilter reveal, HistoryGlobalDrawList result)
    {
        int windowStart = Math.Max(0, first - HistoryGlobalMetrics.LongEdgeRows);

        for (int row = windowStart; row < first; row++)
        {
            if (IsHidden(row) || !reveal.ShowsRow(row))
            {
                continue;
            }

            for (int slot = slotStart[row]; slot < slotStart[row + 1]; slot++)
            {
                int parent = slotParent[slot];

                if (parent >= first && slotLane[slot] != NoLane && parent - row < HistoryGlobalMetrics.LongEdgeRows)
                {
                    result.Add(EdgeOf(row, parent, slotLane[slot]));
                }
            }
        }

        foreach (LongEdge edge in longEdges)
        {
            if (edge.Child < first && edge.Parent >= first && reveal.ShowsRow(edge.Child))
            {
                result.Add(EdgeOf(edge.Child, edge.Parent, edge.Lane));
            }
        }

        foreach (PendingEdge pending in pendingEdges.Values)
        {
            if (pending.Child < first && !IsHidden(pending.Child) && reveal.ShowsRow(pending.Child))
            {
                result.Add(EdgeOf(pending.Child, HistoryCommitStore.MissingParent, slotLane[pending.Slot]));
            }
        }
    }

    private void AddLabels(double left, double right, HistoryGlobalRevealFilter reveal, HistoryGlobalDrawList result)
    {
        if (labelCount == 0)
        {
            return;
        }

        int firstRow = FirstRowAtMost(right + HistoryGlobalMetrics.LabelInset);
        int lastRow = FirstRowBelow(left - maxLabelReach) - 1;

        if (firstRow > lastRow)
        {
            return;
        }

        int index = LowerBoundLabel(firstRow);

        for (; index < labelCount && labelRows[index] <= lastRow; index++)
        {
            AddLabelIfVisible(index, left, right, reveal, result);
        }
    }

    private void AddLabelIfVisible(int index, double left, double right, HistoryGlobalRevealFilter reveal, HistoryGlobalDrawList result)
    {
        int row = labelRows[index];

        if (!reveal.ShowsRow(row))
        {
            return;
        }

        double labelLeft = columnX[row] + labelFrom[index];

        if (labelLeft > right || labelLeft + labelWidth[index] < left)
        {
            return;
        }

        double y = LaneY(nodeLane[row]);
        bool below = labelBand[index] > nodeLane[row];
        double top = below
            ? y + HistoryGlobalMetrics.NodeRadius + HistoryGlobalMetrics.LabelLift
            : y - HistoryGlobalMetrics.NodeRadius - HistoryGlobalMetrics.LabelLift - HistoryGlobalMetrics.LabelHeight;

        result.Add(new HistoryGlobalLabelDraw(row, labelLeft, top, labelWidth[index], isSearching && !reveal.IsActive && hitSet[row], labelPills[index]));
    }

    private int LowerBoundLabel(int row)
    {
        int low = 0;
        int high = labelCount;

        while (low < high)
        {
            int middle = (low + high) >>> 1;

            if (labelRows[middle] < row)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}
