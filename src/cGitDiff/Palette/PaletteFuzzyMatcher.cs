namespace cGitDiff.Palette;

/// <summary>Case-insensitive subsequence matching that prefers runs of characters, word starts and matches in a file name.</summary>
public static class PaletteFuzzyMatcher
{
    private const double RunBonus = 3;
    private const double MatchBonus = 1;
    private const double WordStartBonus = 2;
    private const double FileNameBonus = 6;
    private const double LengthPenalty = 0.01;
    private const string WordSeparators = " /\\-._";

    /// <summary>True when every character of the query appears in the text in order; the score is higher for a better match.</summary>
    public static bool TryMatch(string query, string text, out double score)
    {
        return TryMatchCore(query, text, null, out score);
    }

    /// <summary>As above, and adds the index of each matched character to the list so the text can be highlighted.</summary>
    public static bool TryMatch(string query, string text, List<int> indices, out double score)
    {
        return TryMatchCore(query, text, indices, out score);
    }

    private static bool TryMatchCore(string query, string text, List<int>? indices, out double score)
    {
        score = 0;
        if (query.Length == 0)
        {
            return true;
        }

        var matched = 0;
        var last = -2;
        for (var position = 0; position < text.Length && matched < query.Length; position++)
        {
            if (char.ToLowerInvariant(text[position]) != char.ToLowerInvariant(query[matched]))
            {
                continue;
            }

            score += position == last + 1 ? RunBonus : MatchBonus;
            score += position == 0 || WordSeparators.Contains(text[position - 1]) ? WordStartBonus : 0;
            indices?.Add(position);
            last = position;
            matched++;
        }

        if (matched < query.Length)
        {
            indices?.Clear();
            score = 0;
            return false;
        }

        score -= text.Length * LengthPenalty;
        score += MatchesFileName(query, text) ? FileNameBonus : 0;
        return true;
    }

    private static bool MatchesFileName(string query, string text)
    {
        var start = text.LastIndexOfAny(['/', '\\']) + 1;
        if (start == 0)
        {
            return false;
        }

        var matched = 0;
        for (var position = start; position < text.Length && matched < query.Length; position++)
        {
            if (char.ToLowerInvariant(text[position]) == char.ToLowerInvariant(query[matched]))
            {
                matched++;
            }
        }

        return matched == query.Length;
    }
}
