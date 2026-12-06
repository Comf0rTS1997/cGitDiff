using System.Text.RegularExpressions;

namespace cGitDiff.Core.Rebase;

/// <summary>The comment character git is set to use in the todo list and in message files, from core.commentChar or core.commentString.</summary>
public sealed partial record RebaseCommentSyntax(string? Configured)
{
    public const string DefaultPrefix = "#";

    private const string AutoValue = "auto";
    private const string ScissorsSuffix = " ------------------------ >8 ------------------------";
    private const string LineEnding = "\n";

    private static readonly char[] AutoCandidates = ['#', ';', '@', '!', '$', '%', '^', '&', '|', ':'];

    private static readonly string[] HelpMarkers = ["Rebase ", "Please enter the commit message", "Commands:", "Changes to be committed"];

    public static RebaseCommentSyntax Default { get; } = new((string?)null);

    /// <summary>The prefix of comment lines in the content; with "auto" git picked one that the message does not use, which the help text it wrote gives away.</summary>
    public string PrefixFor(string content)
    {
        if (string.IsNullOrEmpty(Configured))
        {
            return DefaultPrefix;
        }

        return string.Equals(Configured, AutoValue, StringComparison.OrdinalIgnoreCase) ? DetectAuto(content) : Configured;
    }

    /// <summary>Drops the comment lines, and everything after the scissors line that commit.verbose puts before the diff, as git does when it reads the message back.</summary>
    public static string StripComments(string text, string prefix)
    {
        var scissors = prefix + ScissorsSuffix;
        var kept = new List<string>();
        var skippingScaffold = false;

        foreach (var line in text.Replace("\r\n", LineEnding, StringComparison.Ordinal).Split('\n'))
        {
            if (line.StartsWith(scissors, StringComparison.Ordinal))
            {
                break;
            }

            if (prefix != DefaultPrefix && IsSequencerScaffold(line, ref skippingScaffold))
            {
                continue;
            }

            if (!line.StartsWith(prefix, StringComparison.Ordinal))
            {
                kept.Add(line);
            }
        }

        return string.Join(LineEnding, kept).Trim() + LineEnding;
    }

    /// <summary>The sequencer writes its own join headers with a hash sign even when the comment character is another one, so they are told apart by their fixed texts.</summary>
    private static bool IsSequencerScaffold(string line, ref bool skippingScaffold)
    {
        if (SkippedHeaderPattern().IsMatch(line))
        {
            skippingScaffold = true;
            return true;
        }

        if (skippingScaffold && (line.Length == 0 || line == DefaultPrefix || line.StartsWith(DefaultPrefix + ' ', StringComparison.Ordinal)))
        {
            return true;
        }

        skippingScaffold = false;
        return JoinHeaderPattern().IsMatch(line);
    }

    private static string DetectAuto(string content)
    {
        foreach (var line in content.Split('\n'))
        {
            if (line.Length > 2 && AutoCandidates.Contains(line[0]) && line[1] == ' ' && HelpMarkers.Any(marker => line.AsSpan(2).StartsWith(marker, StringComparison.Ordinal)))
            {
                return line[0].ToString();
            }
        }

        return DefaultPrefix;
    }

    [GeneratedRegex(@"^# This is (a combination of \d+ commits\.|the (\d+(st|nd|rd|th) )?commit message( #\d+)?:)\s*$")]
    private static partial Regex JoinHeaderPattern();

    [GeneratedRegex(@"^# The commit message #\d+ will be skipped:\s*$")]
    private static partial Regex SkippedHeaderPattern();
}
