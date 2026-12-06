namespace cGitDiff.Core.History;

/// <summary>The commits matching a search as a bit set and as a list ordered newest first, for stepping through.</summary>
public sealed class HistoryGlobalSearchResult
{
    public HistoryGlobalSearchResult(HistoryGlobalBitSet hits, int[] rows)
    {
        Hits = hits;
        Rows = rows;
    }

    public HistoryGlobalBitSet Hits { get; }

    /// <summary>Row indices in ascending order, which is newest first.</summary>
    public int[] Rows { get; }

    public int Count => Rows.Length;
}
