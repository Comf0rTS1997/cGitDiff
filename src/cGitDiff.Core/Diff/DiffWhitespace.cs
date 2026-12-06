using System.Text;

namespace cGitDiff.Core.Diff;

/// <summary>Reduces a line to the form that is compared when whitespace differences are to be ignored.</summary>
internal static class DiffWhitespace
{
    private const char SingleSpace = ' ';

    public static string Normalize(string line, DiffWhitespaceMode mode)
    {
        return mode switch
        {
            DiffWhitespaceMode.IgnoreAll => RemoveWhitespace(line),
            DiffWhitespaceMode.IgnoreChanges => CollapseWhitespace(line),
            _ => line,
        };
    }

    private static string RemoveWhitespace(string line)
    {
        var builder = new StringBuilder(line.Length);

        foreach (char c in line)
        {
            if (!char.IsWhiteSpace(c))
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    // Like git -b: every run of whitespace is one space, so leading whitespace still counts, and trailing whitespace is ignored.
    private static string CollapseWhitespace(string line)
    {
        var builder = new StringBuilder(line.Length);
        bool pendingSpace = false;

        foreach (char c in line)
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = true;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(SingleSpace);
                pendingSpace = false;
            }

            builder.Append(c);
        }

        return builder.ToString();
    }
}
