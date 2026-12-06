namespace cGitDiff.Core.History;

/// <summary>The index range of one appended batch; the commits sit at FirstIndex up to but not including End.</summary>
public sealed class HistoryStoreAppendedEventArgs : EventArgs
{
    public HistoryStoreAppendedEventArgs(int firstIndex, int count)
    {
        FirstIndex = firstIndex;
        Count = count;
    }

    public int FirstIndex { get; }

    public int Count { get; }

    public int End => FirstIndex + Count;
}
