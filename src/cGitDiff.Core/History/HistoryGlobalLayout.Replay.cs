namespace cGitDiff.Core.History;

public sealed partial class HistoryGlobalLayout
{
    /// <summary>The most rows one read holds the lock for, so a queued writer never makes the UI thread's readers wait for a whole pass.</summary>
    internal const int ReplaySliceRows = 4096;

    /// <summary>The effective time of every row, and the one row the map does not show at the end of the read, or NoRow.</summary>
    internal readonly record struct ReplayTimes(long[] EffectiveSeconds, int HiddenRow);

    /// <summary>Runs inside the read lock before each slice with its first row and end row; tests use it to queue a writer there.</summary>
    internal Action<int, int>? ReplaySliceStarted { get; set; }

    /// <summary>How many writers wait for the lock right now, so a test can tell that its writer is queued.</summary>
    internal int WaitingWriterCount => gate.WaitingWriteCount;

    /// <summary>Reads the effective time of every row in bounded slices under the read lock, so a writer can get in between two slices.</summary>
    internal ReplayTimes ReadReplayTimes(CancellationToken cancellationToken)
    {
        var effective = new long[RowCount];

        for (int end = effective.Length; end > 0; end -= ReplaySliceRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadReplaySlice(effective, Math.Max(0, end - ReplaySliceRows), end);
        }

        return new ReplayTimes(effective, ReadReplayHiddenRow());
    }

    private void ReadReplaySlice(long[] effective, int first, int end)
    {
        gate.EnterReadLock();

        try
        {
            if (rowCount != effective.Length)
            {
                throw new InvalidOperationException("The map changed while the replay plan was read.");
            }

            ReplaySliceStarted?.Invoke(first, end);

            // A parent's row is always greater than its children's, so walking from the oldest row up finishes every parent first.
            for (int row = end - 1; row >= first; row--)
            {
                effective[row] = ReplayEffectiveSecondsOf(row, effective);
            }
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    private int ReadReplayHiddenRow()
    {
        gate.EnterReadLock();

        try
        {
            return IsHidden(wipRow) ? wipRow : NoRow;
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    private long ReplayEffectiveSecondsOf(int row, long[] effective)
    {
        long seconds = store.CommitterTimeOf(row);

        foreach (int parent in store.ParentsOf(row))
        {
            if (parent == HistoryCommitStore.MissingParent)
            {
                continue;
            }

            if (parent <= row)
            {
                throw new InvalidOperationException($"Row {row} lists the parent row {parent}, but a parent must come after its children in the log order.");
            }

            seconds = Math.Max(seconds, effective[parent]);
        }

        return seconds;
    }
}
