using System.Text;

namespace cGitDiff.Shell;

/// <summary>Splits the text typed into the git log box into arguments, the way a shell would, without running a shell.</summary>
public static class ShellGitCommandLine
{
    private const string GitPrefix = "git";
    private const char Quote = '"';
    private const char Escape = '\\';

    /// <summary>The arguments after an optional leading "git"; double quotes group words and a backslash escapes a quote inside them.</summary>
    public static IReadOnlyList<string> Parse(string text)
    {
        var args = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var hasToken = false;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == Escape && inQuotes && index + 1 < text.Length && text[index + 1] == Quote)
            {
                current.Append(Quote);
                index++;
                continue;
            }

            if (character == Quote)
            {
                inQuotes = !inQuotes;
                hasToken = true;
                continue;
            }

            if (char.IsWhiteSpace(character) && !inQuotes)
            {
                Flush(args, current, ref hasToken);
                continue;
            }

            current.Append(character);
            hasToken = true;
        }

        Flush(args, current, ref hasToken);
        return StripGit(args);
    }

    private static void Flush(List<string> args, StringBuilder current, ref bool hasToken)
    {
        if (!hasToken)
        {
            return;
        }

        args.Add(current.ToString());
        current.Clear();
        hasToken = false;
    }

    private static IReadOnlyList<string> StripGit(List<string> args)
    {
        var startsWithGit = args.Count > 0 && string.Equals(args[0], GitPrefix, StringComparison.OrdinalIgnoreCase);
        return startsWithGit ? args.Skip(1).ToList() : args;
    }
}
