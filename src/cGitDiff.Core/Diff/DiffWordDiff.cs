namespace cGitDiff.Core.Diff;

/// <summary>A changed stretch of one line, as a start offset and a length in characters.</summary>
public readonly record struct DiffWordSpan(int Start, int Length);

/// <summary>The changed stretches of a modified line pair; IsWholeLine means the pair is too long or too different, so the caller tints whole lines instead.</summary>
public sealed record DiffWordResult(DiffWordSpan[] OldSpans, DiffWordSpan[] NewSpans, bool IsWholeLine)
{
    public static DiffWordResult WholeLine { get; } = new([], [], true);
}

/// <summary>Word level diff of a modified line pair: Myers over tokens, which are runs of word characters, punctuation or whitespace.</summary>
public static class DiffWordDiff
{
    /// <summary>Lines longer than this get whole-line tint, so one minified line cannot stall a redraw.</summary>
    public const int MaxLineLength = 1000;

    private const int MaxEditDistance = 300;
    private const double MinSharedRatio = 0.25;

    private enum TokenClass
    {
        Word,
        Space,
        Punctuation,
    }

    public static DiffWordResult Compute(string oldText, string newText)
    {
        if (oldText.Length > MaxLineLength || newText.Length > MaxLineLength)
        {
            return DiffWordResult.WholeLine;
        }

        List<DiffWordSpan> oldTokens = Tokenize(oldText);
        List<DiffWordSpan> newTokens = Tokenize(newText);
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        int[] oldIds = ToIds(oldText, oldTokens, ids);
        int[] newIds = ToIds(newText, newTokens, ids);
        DiffEditScript script = DiffMyers.Compute(oldIds, newIds, MaxEditDistance);

        if (SharedLength(oldTokens, script.Deleted) < MinSharedRatio * Math.Max(oldText.Length, newText.Length))
        {
            return DiffWordResult.WholeLine;
        }

        return new DiffWordResult(ToSpans(oldText, oldTokens, script.Deleted), ToSpans(newText, newTokens, script.Inserted), false);
    }

    private static List<DiffWordSpan> Tokenize(string text)
    {
        var tokens = new List<DiffWordSpan>();
        int start = 0;

        while (start < text.Length)
        {
            TokenClass tokenClass = Classify(text[start]);
            int end = start + 1;

            while (end < text.Length && Classify(text[end]) == tokenClass)
            {
                end++;
            }

            tokens.Add(new DiffWordSpan(start, end - start));
            start = end;
        }

        return tokens;
    }

    private static TokenClass Classify(char c)
    {
        if (char.IsWhiteSpace(c))
        {
            return TokenClass.Space;
        }

        return char.IsLetterOrDigit(c) || c == '_' ? TokenClass.Word : TokenClass.Punctuation;
    }

    private static int[] ToIds(string text, List<DiffWordSpan> tokens, Dictionary<string, int> ids)
    {
        var result = new int[tokens.Count];

        for (int i = 0; i < tokens.Count; i++)
        {
            string token = text.Substring(tokens[i].Start, tokens[i].Length);

            if (!ids.TryGetValue(token, out int id))
            {
                id = ids.Count;
                ids[token] = id;
            }

            result[i] = id;
        }

        return result;
    }

    private static int SharedLength(List<DiffWordSpan> tokens, bool[] changed)
    {
        int shared = 0;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (!changed[i])
            {
                shared += tokens[i].Length;
            }
        }

        return shared;
    }

    private static DiffWordSpan[] ToSpans(string text, List<DiffWordSpan> tokens, bool[] changed)
    {
        var spans = new List<DiffWordSpan>();
        int runStart = -1;
        int runEnd = 0;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (!changed[i])
            {
                continue;
            }

            if (runStart >= 0 && IsOnlyWhitespace(text, runEnd, tokens[i].Start))
            {
                runEnd = tokens[i].Start + tokens[i].Length;
                continue;
            }

            if (runStart >= 0)
            {
                spans.Add(new DiffWordSpan(runStart, runEnd - runStart));
            }

            runStart = tokens[i].Start;
            runEnd = tokens[i].Start + tokens[i].Length;
        }

        if (runStart >= 0)
        {
            spans.Add(new DiffWordSpan(runStart, runEnd - runStart));
        }

        return spans.ToArray();
    }

    private static bool IsOnlyWhitespace(string text, int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            if (!char.IsWhiteSpace(text[i]))
            {
                return false;
            }
        }

        return true;
    }
}
