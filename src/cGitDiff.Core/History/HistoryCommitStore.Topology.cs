namespace cGitDiff.Core.History;

public sealed partial class HistoryCommitStore
{
    private int[] topoOrder = [];
    private int topoCount;
    private bool outOfOrder;

    /// <summary>True while every commit sits before its parents, which is the case for streams in git topo order.</summary>
    public bool IsIndexOrderTopological => !outOfOrder;

    /// <summary>Every commit index with children before parents; it equals 0..Count-1 until an out-of-order append such as a reflog-only root.</summary>
    public ReadOnlySpan<int> TopoOrder
    {
        get
        {
            EnsureTopoOrder();
            return topoOrder.AsSpan(0, count);
        }
    }

    /// <summary>Copies the numeric arrays so another thread can compute on them while this thread keeps appending.</summary>
    public HistoryCommitSnapshot CreateSnapshot()
    {
        EnsureTopoOrder();
        int[] parentOffsets = parentStart.AsSpan(0, count + 1).ToArray();
        int[] parents = slotParentIndex.AsSpan(0, slotCount).ToArray();
        BuildChildren(out int[] childOffsets, out int[] children);

        return new HistoryCommitSnapshot(
            count,
            Version,
            ids.AsSpan(0, count).ToArray(),
            authorTimes.AsSpan(0, count).ToArray(),
            committerTimes.AsSpan(0, count).ToArray(),
            parentOffsets,
            parents,
            childOffsets,
            children,
            topoOrder.AsSpan(0, count).ToArray());
    }

    private void ParentArrivedBeforeChild()
    {
        outOfOrder = true;
    }

    private void EnsureTopoOrder()
    {
        if (topoCount == count)
        {
            return;
        }

        if (topoOrder.Length < count)
        {
            Array.Resize(ref topoOrder, Math.Max(topoOrder.Length * GrowthFactor, count));
        }

        if (outOfOrder)
        {
            RebuildTopoOrder();
        }
        else
        {
            for (int i = topoCount; i < count; i++)
            {
                topoOrder[i] = i;
            }
        }

        topoCount = count;
    }

    private void RebuildTopoOrder()
    {
        int[] waitingChildren = CountChildren();
        int tail = 0;

        for (int i = 0; i < count; i++)
        {
            if (waitingChildren[i] == 0)
            {
                topoOrder[tail++] = i;
            }
        }

        for (int head = 0; head < tail; head++)
        {
            foreach (int parent in ParentsOf(topoOrder[head]))
            {
                if (parent != MissingParent && --waitingChildren[parent] == 0)
                {
                    topoOrder[tail++] = parent;
                }
            }
        }

        if (tail != count)
        {
            throw new InvalidOperationException("The commit parent links contain a cycle.");
        }
    }

    private int[] CountChildren()
    {
        var childCounts = new int[count];

        for (int slot = 0; slot < slotCount; slot++)
        {
            int parent = slotParentIndex[slot];

            if (parent != MissingParent)
            {
                childCounts[parent]++;
            }
        }

        return childCounts;
    }

    private void BuildChildren(out int[] offsets, out int[] children)
    {
        int[] childCounts = CountChildren();
        offsets = new int[count + 1];

        for (int i = 0; i < count; i++)
        {
            offsets[i + 1] = offsets[i] + childCounts[i];
        }

        children = new int[offsets[count]];
        int[] cursor = offsets.AsSpan(0, count).ToArray();

        for (int slot = 0; slot < slotCount; slot++)
        {
            int parent = slotParentIndex[slot];

            if (parent != MissingParent)
            {
                children[cursor[parent]++] = slotOwner[slot];
            }
        }
    }
}
