namespace cGitDiff.Core.History;

public sealed partial class HistoryGlobalLayout
{
    private const byte TopBendFlag = 0x80;
    private const byte BandMask = 0x7F;
    private const int InitialSlotsPerRow = 2;
    private const int InitialBendsPerRow = 3;

    private readonly List<LongEdge> longEdges = [];
    private readonly Dictionary<int, PendingEdge> pendingEdges = [];

    private ushort[] nodeLane = [];
    private int[] slotStart = [];
    private int[] slotParent = [];
    private ushort[] slotLane = [];
    private int[] bendStart = [];
    private byte[] bends = [];
    private int slotCount;
    private int bendCount;

    private readonly record struct LongEdge(int Child, int Parent, ushort Lane);

    private readonly record struct PendingEdge(int Child, int Slot);

    private void InitializeRows()
    {
        nodeLane = new ushort[InitialRows];
        rowClass = new byte[InitialRows];
        slotStart = new int[InitialRows + 1];
        slotParent = new int[InitialRows * InitialSlotsPerRow];
        slotLane = new ushort[InitialRows * InitialSlotsPerRow];
        bendStart = new int[InitialRows + 1];
        bends = new byte[InitialRows * InitialBendsPerRow];
    }

    private void ExtendRows(int first, int end)
    {
        EnsureRowCapacity(end);

        for (int row = first; row < end; row++)
        {
            RegisterSlots(row);
            ResolveChildren(row);
            BuildBends(row);
            ExtendHighlights(row);
            ExtendLabels(row);
            PlaceColumn(row);
            AddSpansFor(row);
            rowCount = row + 1;
        }
    }

    private void RegisterSlots(int row)
    {
        nodeLane[row] = lanes.NodeLanes[row];
        ReadOnlySpan<int> parents = store.ParentsOf(row);
        int firstSlot = slotStart[row];
        EnsureSlotCapacity(firstSlot + parents.Length);
        slotStart[row + 1] = firstSlot + parents.Length;
        slotCount = firstSlot + parents.Length;
        FillSlotLanes(row, firstSlot, parents.Length);
        DropEdgesOnCutLanes(row);

        for (int k = 0; k < parents.Length; k++)
        {
            int slot = firstSlot + k;
            slotParent[slot] = parents[k];

            if (parents[k] != HistoryCommitStore.MissingParent && parents[k] < row)
            {
                AddLongEdgeIfNeeded(row, parents[k], slotLane[slot]);
            }
            else if (slotLane[slot] != NoLane)
            {
                pendingEdges[slot] = new PendingEdge(row, slot);
            }
        }
    }

    /// <summary>A lane the layout cuts is free for others from this row on, so edges still waiting for a parent in it lose their lane and draw as stubs.</summary>
    private void DropEdgesOnCutLanes(int row)
    {
        ulong cutLanes = 0;
        HistoryGraphRow laneRow = lanes.GetRow(row);

        foreach (HistoryGraphSegment segment in laneRow.Segments)
        {
            if (segment.Kind == HistoryGraphSegmentKind.CollapsedEnd)
            {
                cutLanes |= 1UL << segment.From;
            }
        }

        if (cutLanes == 0)
        {
            return;
        }

        foreach (PendingEdge edge in pendingEdges.Values.ToArray())
        {
            if ((cutLanes & (1UL << slotLane[edge.Slot])) != 0)
            {
                slotLane[edge.Slot] = NoLane;
                pendingEdges.Remove(edge.Slot);
            }
        }
    }

    private void FillSlotLanes(int row, int firstSlot, int parentCount)
    {
        HistoryGraphRow laneRow = lanes.GetRow(row);
        int next = 0;

        foreach (HistoryGraphSegment segment in laneRow.Segments)
        {
            if (next >= parentCount)
            {
                break;
            }

            if (segment.Kind == HistoryGraphSegmentKind.Outgoing)
            {
                slotLane[firstSlot + next++] = segment.To;
            }
            else if (segment.Kind == HistoryGraphSegmentKind.CollapsedStart)
            {
                slotLane[firstSlot + next++] = NoLane;
            }
        }

        for (; next < parentCount; next++)
        {
            slotLane[firstSlot + next] = NoLane;
        }
    }

    private void ResolveChildren(int row)
    {
        foreach (int child in store.ChildrenOf(row))
        {
            if (child >= row)
            {
                continue;
            }

            ReadOnlySpan<int> parents = store.ParentsOf(child);
            int firstSlot = slotStart[child];

            for (int k = 0; k < parents.Length; k++)
            {
                if (parents[k] != row)
                {
                    continue;
                }

                bool wasWaiting = RemovePending(child, firstSlot + k);
                slotParent[firstSlot + k] = row;

                if (wasWaiting)
                {
                    AddLongEdgeIfNeeded(child, row, slotLane[firstSlot + k]);
                }
            }
        }
    }

    private bool RemovePending(int child, int slot)
    {
        return pendingEdges.Remove(slot);
    }

    private void AddLongEdgeIfNeeded(int child, int parent, ushort lane)
    {
        if (lane != NoLane && parent - child >= HistoryGlobalMetrics.LongEdgeRows)
        {
            longEdges.Add(new LongEdge(child, parent, lane));
        }
    }

    private void BuildBends(int row)
    {
        bendStart[row] = bendCount;
        int lane = nodeLane[row];
        int firstSlot = slotStart[row];

        for (int slot = firstSlot; slot < slotStart[row + 1]; slot++)
        {
            AddBands(lane, slotLane[slot], 0);
        }

        foreach (int child in store.ChildrenOf(row))
        {
            if (child >= row)
            {
                continue;
            }

            ReadOnlySpan<int> parents = store.ParentsOf(child);

            for (int k = 0; k < parents.Length; k++)
            {
                if (parents[k] == row)
                {
                    AddBands(slotLane[slotStart[child] + k], lane, TopBendFlag);
                }
            }
        }

        bendStart[row + 1] = bendCount;
    }

    private void AddBands(int laneA, int laneB, byte flag)
    {
        if (laneA == NoLane || laneB == NoLane)
        {
            return;
        }

        int low = Math.Min(laneA, laneB);
        int high = Math.Max(laneA, laneB);
        EnsureBendCapacity(bendCount + (high - low));

        for (int band = low + 1; band <= high; band++)
        {
            bends[bendCount++] = (byte)(band | flag);
        }
    }

    private void EnsureRowCapacity(int rows)
    {
        if (rows < nodeLane.Length)
        {
            return;
        }

        int capacity = Math.Max(nodeLane.Length * GrowthFactor, rows + 1);
        Array.Resize(ref nodeLane, capacity);
        Array.Resize(ref slotStart, capacity + 1);
        Array.Resize(ref bendStart, capacity + 1);
        Array.Resize(ref columnX, capacity);
        Array.Resize(ref rowClass, capacity);
    }

    private void EnsureSlotCapacity(int slots)
    {
        if (slots <= slotParent.Length)
        {
            return;
        }

        int capacity = Math.Max(slotParent.Length * GrowthFactor, slots);
        Array.Resize(ref slotParent, capacity);
        Array.Resize(ref slotLane, capacity);
    }

    private void EnsureBendCapacity(int needed)
    {
        if (needed > bends.Length)
        {
            Array.Resize(ref bends, Math.Max(bends.Length * GrowthFactor, needed));
        }
    }
}
