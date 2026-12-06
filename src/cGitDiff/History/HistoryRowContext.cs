using cGitDiff.Core.Bisect;
using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>What row view models read from: the loaded commits, their lanes, the ref pills and the bisect state.</summary>
public sealed class HistoryRowContext
{
    public HistoryRowContext(HistoryCommitStore store, HistoryGraphLayout layout, HistoryRefIndex refs, TimeProvider time, IBisectSession bisect)
    {
        Store = store;
        Layout = layout;
        Refs = refs;
        Time = time;
        Bisect = bisect;
    }

    public HistoryCommitStore Store { get; }

    public HistoryGraphLayout Layout { get; }

    public HistoryRefIndex Refs { get; set; }

    public TimeProvider Time { get; }

    public IBisectSession Bisect { get; }
}

/// <summary>How a row looks while a bisect runs: untouched, inside the candidate range, or faded outside it.</summary>
public enum HistoryBisectRowState
{
    Off,
    InRange,
    OutOfRange,
}
