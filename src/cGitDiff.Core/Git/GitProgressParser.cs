using System.Globalization;
using System.Text.RegularExpressions;

namespace cGitDiff.Core.Git;

/// <summary>Parses git's `--progress` stderr lines such as "Receiving objects:  45% (450/1000)".</summary>
public static partial class GitProgressParser
{
    public const int UnknownPercent = -1;

    public static bool TryParse(string line, out GitProgress progress)
    {
        progress = default;
        Match match = ProgressLine().Match(line);

        if (!match.Success)
        {
            return false;
        }

        int percent = match.Groups["percent"].Success
            ? int.Parse(match.Groups["percent"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture)
            : UnknownPercent;
        long current = ParseCount(match.Groups["current"]);
        long total = ParseCount(match.Groups["total"]);
        progress = new GitProgress(match.Groups["phase"].Value.Trim(), percent, current, total);
        return true;
    }

    private static long ParseCount(Group group)
    {
        return group.Success ? long.Parse(group.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) : 0;
    }

    [GeneratedRegex(@"^(?:remote:\s+)?(?<phase>[A-Za-z][A-Za-z ]*?):\s+(?:(?<percent>\d+)%\s*)?(?:\((?<current>\d+)/(?<total>\d+)\))", RegexOptions.CultureInvariant)]
    private static partial Regex ProgressLine();
}
