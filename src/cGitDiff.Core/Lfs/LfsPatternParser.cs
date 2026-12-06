namespace cGitDiff.Core.Lfs;

/// <summary>Reads the lines of one .gitattributes file that send a pattern through Git LFS.</summary>
internal static class LfsPatternParser
{
    private const string LfsFilter = "filter=lfs";
    private const string LockableAttribute = "lockable";
    private const string CommentPrefix = "#";
    private const string MacroPrefix = "[attr]";
    private const int NoClosingQuote = -1;
    private const char Quote = '"';
    private const char Escape = '\\';
    private const char LineFeed = '\n';
    private static readonly char[] Blanks = [' ', '\t'];

    public static IReadOnlyList<LfsPattern> Parse(string source, string content)
    {
        var patterns = new List<LfsPattern>();

        foreach (string raw in content.Split(LineFeed))
        {
            string line = raw.Trim();

            if (line.Length == 0 || line.StartsWith(CommentPrefix, StringComparison.Ordinal) || line.StartsWith(MacroPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            (string pattern, string[] attributes) = Split(line);

            if (pattern.Length > 0 && attributes.Contains(LfsFilter, StringComparer.Ordinal))
            {
                patterns.Add(new LfsPattern(pattern, source, attributes.Contains(LockableAttribute, StringComparer.Ordinal)));
            }
        }

        return patterns;
    }

    private static (string Pattern, string[] Attributes) Split(string line)
    {
        if (line[0] != Quote)
        {
            string[] tokens = line.Split(Blanks, StringSplitOptions.RemoveEmptyEntries);
            return (tokens[0], tokens[1..]);
        }

        int close = ClosingQuote(line);

        if (close < 0)
        {
            return (string.Empty, []);
        }

        string pattern = line[1..close].Replace($"{Escape}{Quote}", Quote.ToString(), StringComparison.Ordinal);
        return (pattern, line[(close + 1)..].Split(Blanks, StringSplitOptions.RemoveEmptyEntries));
    }

    private static int ClosingQuote(string line)
    {
        for (int index = 1; index < line.Length; index++)
        {
            if (line[index] == Escape)
            {
                index++;
            }
            else if (line[index] == Quote)
            {
                return index;
            }
        }

        return NoClosingQuote;
    }
}
