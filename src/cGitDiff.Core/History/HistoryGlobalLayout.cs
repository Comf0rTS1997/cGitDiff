using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

/// <summary>What a retarget did: the new refs only changed pills and colours, or the commits have to be loaded again.</summary>
public enum HistoryGlobalRetarget
{
    Applied,
    NeedsReload,
}

/// <summary>The size of the whole map in world units.</summary>
public readonly record struct HistoryGlobalBounds(double Left, double Right, double Top, double Bottom)
{
    public double Width => Right - Left;

    public double Height => Bottom - Top;
}

/// <summary>A map of every commit object: x is a column that grows to the left with age, y is a lane.</summary>
public sealed partial class HistoryGlobalLayout : IDisposable
{
    private const int InitialRows = 1024;
    private const int GrowthFactor = 2;
    private const ushort NoLane = ushort.MaxValue;
    private const int NoRow = -1;

    private readonly ReaderWriterLockSlim gate = new(LockRecursionPolicy.NoRecursion);
    private readonly HistoryCommitStore store = new();
    private readonly HistoryGraphLayout lanes = new(new HistoryGraphLayoutOptions { Mode = HistoryGraphLayoutMode.Lanes, MaxLanes = HistoryGlobalMetrics.MaxLanes });
    private readonly IHistoryGlobalTextMeasurer measurer;

    private HistoryGlobalRefSet refs;
    private int rowCount;
    private long version;
    private bool isComplete;
    private bool isClosed;

    public HistoryGlobalLayout(IHistoryGlobalTextMeasurer measurer, HistoryGlobalRefSet refs)
    {
        this.measurer = measurer;
        this.refs = refs;
        InitializeRows();
        InitializeColumns();
        InitializeLabels();
    }

    /// <summary>Raised on the appending thread after each batch and after each retarget.</summary>
    public event EventHandler? Changed;

    public int RowCount
    {
        get
        {
            gate.EnterReadLock();

            try
            {
                return rowCount;
            }
            finally
            {
                gate.ExitReadLock();
            }
        }
    }

    /// <summary>True once the log stream has ended, so no parent will arrive any more.</summary>
    public bool IsComplete => Volatile.Read(ref isComplete);

    /// <summary>Grows with every change of the picture; cached drawings are stale when it differs.</summary>
    public long Version => Interlocked.Read(ref version);

    public HistoryGlobalRefSet Refs => refs;

    /// <summary>How many lane rows the map uses so far.</summary>
    public int LaneCount
    {
        get
        {
            gate.EnterReadLock();

            try
            {
                return lanes.LaneCount;
            }
            finally
            {
                gate.ExitReadLock();
            }
        }
    }

    /// <summary>How many times a lane that sat idle longest was cut to stay within the lane limit.</summary>
    public int CutLaneCount
    {
        get
        {
            gate.EnterReadLock();

            try
            {
                return lanes.CutLaneCount;
            }
            finally
            {
                gate.ExitReadLock();
            }
        }
    }

    /// <summary>True once the layout was disposed; later writes are ignored, so work that still runs for it ends quietly.</summary>
    public bool IsClosed => Volatile.Read(ref isClosed);

    /// <summary>Closes the layout; the lock is left to the collector because a late reader or writer may still be inside it.</summary>
    public void Dispose()
    {
        Volatile.Write(ref isClosed, true);
    }

    /// <summary>Adds a batch of commits, newest first, and lays out only those rows.</summary>
    public void Append(ReadOnlySpan<HistoryCommitHeader> batch)
    {
        gate.EnterWriteLock();

        try
        {
            if (isClosed)
            {
                return;
            }

            int first = store.Count;
            store.Append(batch);
            lanes.Extend(store);
            ExtendRows(first, store.Count);
            Interlocked.Increment(ref version);
        }
        finally
        {
            gate.ExitWriteLock();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void MarkComplete()
    {
        gate.EnterWriteLock();

        try
        {
            if (isClosed)
            {
                return;
            }

            Volatile.Write(ref isComplete, true);
            Interlocked.Increment(ref version);
        }
        finally
        {
            gate.ExitWriteLock();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool TryGetRow(GitObjectId id, out int row)
    {
        gate.EnterReadLock();

        try
        {
            return store.TryGetIndex(id, out row);
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    public GitObjectId IdOf(int row)
    {
        gate.EnterReadLock();

        try
        {
            return store.IdOf(row);
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    /// <summary>The map's size so far; the left edge grows while history is still streaming in.</summary>
    public HistoryGlobalBounds GetBounds()
    {
        gate.EnterReadLock();

        try
        {
            return BoundsCore();
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    /// <summary>Whether the candidate is an ancestor of the descendant (or the same commit) among the commits loaded so far.</summary>
    public HistoryAncestry IsAncestorOrSelf(GitObjectId candidate, GitObjectId descendant)
    {
        gate.EnterReadLock();

        try
        {
            return store.IsAncestorOrSelf(candidate, descendant);
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    /// <summary>The world position of a row's node; false when the row does not exist yet.</summary>
    public bool TryGetPosition(int row, out double x, out double y)
    {
        gate.EnterReadLock();

        try
        {
            if ((uint)row >= (uint)rowCount)
            {
                x = 0;
                y = 0;
                return false;
            }

            x = columnX[row];
            y = LaneY(nodeLane[row]);
            return true;
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    internal static double LaneY(int lane)
    {
        return HistoryGlobalMetrics.PaddingTop + (lane * HistoryGlobalMetrics.LaneHeight);
    }

    private HistoryGlobalBounds BoundsCore()
    {
        if (rowCount == 0)
        {
            return new HistoryGlobalBounds(0, 0, 0, 0);
        }

        double bottomRoom = labelBelowBand >= lanes.LaneCount
            ? HistoryGlobalMetrics.NodeRadius + HistoryGlobalMetrics.LabelLift + HistoryGlobalMetrics.LabelHeight
            : 0;

        double height = HistoryGlobalMetrics.PaddingTop + ((lanes.LaneCount - 1) * HistoryGlobalMetrics.LaneHeight) + bottomRoom + HistoryGlobalMetrics.Padding;
        return new HistoryGlobalBounds(minX - HistoryGlobalMetrics.Padding, maxX + HistoryGlobalMetrics.Padding, 0, height);
    }

    private void RaiseChanged()
    {
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
