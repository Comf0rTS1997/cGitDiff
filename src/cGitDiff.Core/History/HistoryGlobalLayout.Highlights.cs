using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

/// <summary>How many nodes each highlight group holds, for the legend.</summary>
public readonly record struct HistoryGlobalLegendCounts(int Default, int Current, int Other, int Stash, int Lost, int Uncommitted, int Bisect, int Commits);

public sealed partial class HistoryGlobalLayout
{
    private readonly HistoryGlobalBitSet defaultSet = new();
    private readonly HistoryGlobalBitSet currentSet = new();
    private readonly HistoryGlobalBitSet reachableSet = new();
    private readonly HistoryGlobalBitSet headReachSet = new();
    private readonly HistoryGlobalBitSet stashSet = new();
    private readonly HistoryGlobalBitSet bisectSet = new();

    private readonly Dictionary<int, BisectMark> bisectMarks = [];

    private HistoryGlobalBitSet hitSet = new();
    private byte[] rowClass = [];
    private int[] hitRows = [];
    private int wipRow = NoRow;
    private int headRow = NoRow;
    private long highlightVersion;
    private bool isSearching;
    private bool isBisecting;

    /// <summary>Grows whenever colours, pills, hits or the bisect range change; chunk drawings are stale when it differs.</summary>
    public long HighlightVersion => Interlocked.Read(ref highlightVersion);

    public HistoryGlobalLegendCounts GetLegendCounts()
    {
        gate.EnterReadLock();

        try
        {
            int special = stashSet.Count + (wipRow >= 0 ? 1 : 0);
            int commits = rowCount - special;
            int other = reachableSet.Count - defaultSet.Count - currentSet.Count;
            return new HistoryGlobalLegendCounts(defaultSet.Count, currentSet.Count, other, stashSet.Count, commits - reachableSet.Count, uncommitted.Count, bisectSet.Count, commits);
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    /// <summary>The row of the commit HEAD points at, or -1 while it has not streamed in yet.</summary>
    public int HeadRow
    {
        get
        {
            gate.EnterReadLock();

            try
            {
                return headRow;
            }
            finally
            {
                gate.ExitReadLock();
            }
        }
    }

    public int UncommittedRow
    {
        get
        {
            gate.EnterReadLock();

            try
            {
                return wipRow;
            }
            finally
            {
                gate.ExitReadLock();
            }
        }
    }

    public HistoryGlobalUncommitted Uncommitted
    {
        get
        {
            gate.EnterReadLock();

            try
            {
                return uncommitted;
            }
            finally
            {
                gate.ExitReadLock();
            }
        }
    }

    public HistoryGlobalRetarget Retarget(HistoryGlobalRefSet newRefs)
    {
        gate.EnterWriteLock();

        try
        {
            if (isClosed)
            {
                return HistoryGlobalRetarget.Applied;
            }

            if (!refs.HasSameRowSet(newRefs, wipRow >= 0) || newRefs.TipIds.Any(tip => !store.Contains(tip)))
            {
                return HistoryGlobalRetarget.NeedsReload;
            }

            refs = newRefs;
            RecomputeHighlights();

            if (RebuildLabels())
            {
                RelayoutColumns();
            }

            Interlocked.Increment(ref highlightVersion);
            Interlocked.Increment(ref version);
        }
        finally
        {
            gate.ExitWriteLock();
        }

        RaiseChanged();
        return HistoryGlobalRetarget.Applied;
    }

    /// <summary>Recomputes only the highlight sets from new refs; this is the work a refs change costs when no pill moved.</summary>
    public void RecomputeHighlightsOnly(HistoryGlobalRefSet newRefs)
    {
        gate.EnterWriteLock();

        try
        {
            if (isClosed)
            {
                return;
            }

            refs = newRefs;
            RecomputeHighlights();
            Interlocked.Increment(ref highlightVersion);
        }
        finally
        {
            gate.ExitWriteLock();
        }
    }

    public void SetUncommitted(HistoryGlobalUncommitted state)
    {
        gate.EnterWriteLock();

        try
        {
            if (isClosed)
            {
                return;
            }

            bool wasShown = !IsHidden(wipRow);
            uncommitted = state;

            if (wipRow >= 0 && wasShown != !IsHidden(wipRow))
            {
                ChangeUncommittedVisibility();
            }
            else if (wipRow >= 0)
            {
                int index = Array.BinarySearch(labelRows, 0, labelCount, wipRow);

                if (index >= 0)
                {
                    labelPills[index] = [UncommittedPill(state)];
                }
            }

            Interlocked.Increment(ref highlightVersion);
            Interlocked.Increment(ref version);
        }
        finally
        {
            gate.ExitWriteLock();
        }

        RaiseChanged();
    }

    /// <summary>The uncommitted node exists only while the worktree has changes; a clean worktree leaves its row empty and unseen.</summary>
    private bool IsHidden(int row)
    {
        return row >= 0 && row == wipRow && uncommitted.Count == 0;
    }

    /// <summary>The node appears or disappears, which adds or drops its label, so the columns are placed again.</summary>
    private void ChangeUncommittedVisibility()
    {
        RebuildLabels();
        RelayoutColumns();
    }

    /// <summary>Marks the commits inside a bisect range and gives the marked ones their good, bad, skipped or testing pill; null ends the bisect highlight.</summary>
    public void ApplyBisect(Func<GitObjectId, bool>? inRange, Func<GitObjectId, BisectMark>? markOf)
    {
        gate.EnterWriteLock();

        try
        {
            if (isClosed)
            {
                return;
            }

            bisectSet.Clear();
            bisectMarks.Clear();
            isBisecting = inRange is not null;
            ReadBisect(inRange, markOf);

            if (RebuildLabels())
            {
                RelayoutColumns();
            }

            Interlocked.Increment(ref highlightVersion);
            Interlocked.Increment(ref version);
        }
        finally
        {
            gate.ExitWriteLock();
        }

        RaiseChanged();
    }

    private void ReadBisect(Func<GitObjectId, bool>? inRange, Func<GitObjectId, BisectMark>? markOf)
    {
        for (int row = 0; inRange is not null && row < rowCount; row++)
        {
            GitObjectId id = store.IdOf(row);

            if (inRange(id))
            {
                bisectSet.Add(row);
            }

            BisectMark mark = markOf?.Invoke(id) ?? BisectMark.None;

            if (mark != BisectMark.None)
            {
                bisectMarks[row] = mark;
            }
        }
    }

    /// <summary>Sets the search hits; null clears the search.</summary>
    public void ApplySearch(HistoryGlobalSearchResult? result)
    {
        gate.EnterWriteLock();

        try
        {
            if (isClosed)
            {
                return;
            }

            isSearching = result is not null;
            hitSet = result?.Hits ?? new HistoryGlobalBitSet();
            hitRows = result?.Rows ?? [];
            Interlocked.Increment(ref highlightVersion);
            Interlocked.Increment(ref version);
        }
        finally
        {
            gate.ExitWriteLock();
        }

        RaiseChanged();
    }

    internal HistoryGlobalNodeClass ClassOf(int row)
    {
        return (HistoryGlobalNodeClass)rowClass[row];
    }

    private HistoryGlobalNodeClass ComputeClass(int row)
    {
        if (row == wipRow)
        {
            return HistoryGlobalNodeClass.Uncommitted;
        }

        if (stashSet[row])
        {
            return HistoryGlobalNodeClass.Stash;
        }

        if (!reachableSet[row])
        {
            return HistoryGlobalNodeClass.Lost;
        }

        if (defaultSet[row])
        {
            return HistoryGlobalNodeClass.Default;
        }

        return currentSet[row] ? HistoryGlobalNodeClass.Current : HistoryGlobalNodeClass.Other;
    }

    internal HistoryGlobalNodeClass EdgeClassOf(int child, int parent)
    {
        return EdgeClassBetween(ClassOf(child), parent < 0 ? HistoryGlobalNodeClass.Other : ClassOf(parent));
    }

    internal static HistoryGlobalNodeClass EdgeClassBetween(HistoryGlobalNodeClass childClass, HistoryGlobalNodeClass parentClass)
    {
        if (childClass is HistoryGlobalNodeClass.Stash or HistoryGlobalNodeClass.Uncommitted or HistoryGlobalNodeClass.Lost)
        {
            return childClass;
        }

        if (childClass == HistoryGlobalNodeClass.Current && parentClass != HistoryGlobalNodeClass.Other)
        {
            return HistoryGlobalNodeClass.Current;
        }

        return childClass == HistoryGlobalNodeClass.Default && parentClass == HistoryGlobalNodeClass.Default
            ? HistoryGlobalNodeClass.Default
            : HistoryGlobalNodeClass.Other;
    }

    internal HistoryGlobalNodeFlags FlagsOf(int row)
    {
        HistoryGlobalNodeFlags flags = HistoryGlobalNodeFlags.None;

        if (isSearching && hitSet[row])
        {
            flags |= HistoryGlobalNodeFlags.Hit;
        }

        if (isBisecting && bisectSet[row])
        {
            flags |= HistoryGlobalNodeFlags.InBisect;
        }

        return row == headRow ? flags | HistoryGlobalNodeFlags.Head : flags;
    }

    private void ExtendHighlights(int row)
    {
        GitObjectId id = store.IdOf(row);

        if (id == HistoryGlobalIds.Uncommitted)
        {
            wipRow = row;
            rowClass[row] = (byte)HistoryGlobalNodeClass.Uncommitted;
            return;
        }

        if (refs.StashById.ContainsKey(id))
        {
            stashSet.Add(row);
            rowClass[row] = (byte)HistoryGlobalNodeClass.Stash;
            return;
        }

        bool isDefault = id == refs.DefaultTipId;
        bool isHead = id == refs.HeadId;
        bool isTip = refs.TipIds.Contains(id);

        foreach (int child in store.ChildrenOf(row))
        {
            if (child >= row || stashSet[child] || child == wipRow)
            {
                continue;
            }

            isDefault |= defaultSet[child];
            isHead |= headReachSet[child];
            isTip |= reachableSet[child];
        }

        AddToSets(row, isDefault, isHead, isTip);
        rowClass[row] = (byte)ComputeClass(row);

        if (id == refs.HeadId)
        {
            headRow = row;
        }
    }

    private void AddToSets(int row, bool isDefault, bool isHead, bool isTip)
    {
        if (isDefault)
        {
            defaultSet.Add(row);
        }

        if (isHead)
        {
            headReachSet.Add(row);

            if (!isDefault)
            {
                currentSet.Add(row);
            }
        }

        if (isTip)
        {
            reachableSet.Add(row);
        }
    }

    private void RecomputeHighlights()
    {
        defaultSet.Clear();
        currentSet.Clear();
        reachableSet.Clear();
        headReachSet.Clear();
        stashSet.Clear();
        wipRow = NoRow;
        headRow = NoRow;

        for (int row = 0; row < rowCount; row++)
        {
            ExtendHighlights(row);
        }

        RebuildSpans();
    }
}
