using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

public sealed partial class HistoryGlobalLayout
{
    private const int MinShaPrefixLength = 4;
    private const int ShaBufferLength = 64;
    private const int CancelCheckInterval = 8192;

    /// <summary>Finds the commits whose message, author, SHA prefix or ref name contains the text; null for blank text.</summary>
    public HistoryGlobalSearchResult? Search(string text, CancellationToken cancellationToken)
    {
        string query = text.Trim();

        if (query.Length == 0)
        {
            return null;
        }

        gate.EnterReadLock();

        try
        {
            var hits = new HistoryGlobalBitSet();
            bool[] authorMatches = MatchAuthors(query);
            bool useSha = query.Length >= MinShaPrefixLength && IsHex(query);
            string shaPrefix = query.ToLowerInvariant();

            for (int row = 0; row < rowCount; row++)
            {
                if ((row % CancelCheckInterval) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                if (!IsHidden(row) && RowMatches(row, query, authorMatches, useSha, shaPrefix))
                {
                    hits.Add(row);
                }
            }

            AddRefNameHits(query, hits);
            return new HistoryGlobalSearchResult(hits, hits.ToArray());
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    private bool[] MatchAuthors(string query)
    {
        var matches = new bool[store.DistinctAuthorCount];

        for (int key = 0; key < matches.Length; key++)
        {
            matches[key] = store.NameOfKey(key).Contains(query, StringComparison.OrdinalIgnoreCase);
        }

        return matches;
    }

    private bool RowMatches(int row, string query, bool[] authorMatches, bool useSha, string shaPrefix)
    {
        if (store.SubjectOf(row).Contains(query, StringComparison.OrdinalIgnoreCase) || authorMatches[store.AuthorKeyOf(row)])
        {
            return true;
        }

        if (!useSha)
        {
            return false;
        }

        Span<char> buffer = stackalloc char[ShaBufferLength];
        return store.IdOf(row).TryFormat(buffer, out int written) && buffer[..written].StartsWith(shaPrefix, StringComparison.Ordinal);
    }

    private void AddRefNameHits(string query, HistoryGlobalBitSet hits)
    {
        for (int index = 0; index < labelCount; index++)
        {
            foreach (HistoryGlobalPill pill in labelPills[index])
            {
                if (pill.Kind != HistoryGlobalPillKind.Overflow && !pill.IsBisect && pill.Text.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    hits.Add(labelRows[index]);
                    break;
                }
            }
        }

        AddHiddenRefNames(query, hits);
    }

    private void AddHiddenRefNames(string query, HistoryGlobalBitSet hits)
    {
        foreach ((GitObjectId id, System.Collections.Immutable.ImmutableArray<HistoryGlobalPill> pills) in refs.PillsById)
        {
            if (pills.Length > HistoryGlobalMetrics.MaxPillsPerLabel && store.TryGetIndex(id, out int row) && pills.Any(pill => pill.Text.Contains(query, StringComparison.OrdinalIgnoreCase)))
            {
                hits.Add(row);
            }
        }
    }

    private static bool IsHex(string text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}
