using System.Text.RegularExpressions;

namespace cGitDiff.Safety;

/// <summary>Matches branch names against protected patterns where * stands for any run of characters.</summary>
public static class SafetyBranchPatterns
{
    private const string Wildcard = "*";
    private const string WildcardRegex = ".*";

    public static bool IsMatch(IEnumerable<string> patterns, string branchName)
    {
        return patterns.Any(pattern => IsMatch(pattern, branchName));
    }

    public static bool IsMatch(string pattern, string branchName)
    {
        var trimmed = pattern.Trim();
        if (trimmed.Length == 0)
        {
            return false;
        }

        var regex = "^" + Regex.Escape(trimmed).Replace(Regex.Escape(Wildcard), WildcardRegex, StringComparison.Ordinal) + "$";
        return Regex.IsMatch(branchName, regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
