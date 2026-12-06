using System.Globalization;
using System.Text.RegularExpressions;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.Stash;

/// <summary>Parses the records of `git stash list` printed with <see cref="Format"/>.</summary>
internal static partial class StashListParser
{
    public const string Format = "--format=%gd%x00%H%x00%gs%x00%ct";

    private const string IndexPrefix = "stash@{";
    private const char IndexSuffix = '}';
    private const string NoBranchText = "(no branch)";
    private const int FieldCount = 4;

    public static StashEntry Parse(GitRecord record)
    {
        var fields = new string[FieldCount];
        GitRecord.FieldEnumerator enumerator = record.NulFields();

        for (int i = 0; i < FieldCount; i++)
        {
            if (!enumerator.MoveNext())
            {
                throw new InvalidDataException($"A stash list record has {i} fields, expected {FieldCount}.");
            }

            fields[i] = GitRecord.Decode(enumerator.Current);
        }

        (string? branch, string message) = SplitSubject(fields[2]);
        return new StashEntry(ParseIndex(fields[0]), GitObjectId.Parse(fields[1]), message, branch, ParseTime(fields[3]));
    }

    private static int ParseIndex(string reference)
    {
        if (!reference.StartsWith(IndexPrefix, StringComparison.Ordinal) || reference[^1] != IndexSuffix)
        {
            throw new InvalidDataException($"Not a stash reference: '{reference}'.");
        }

        return int.Parse(reference.AsSpan(IndexPrefix.Length, reference.Length - IndexPrefix.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture);
    }

    private static DateTimeOffset ParseTime(string seconds)
    {
        return DateTimeOffset.FromUnixTimeSeconds(long.Parse(seconds, NumberStyles.None, CultureInfo.InvariantCulture));
    }

    private static (string? Branch, string Message) SplitSubject(string subject)
    {
        Match match = Subject().Match(subject);

        if (!match.Success)
        {
            return (null, subject);
        }

        string branch = match.Groups["branch"].Value;
        return (branch == NoBranchText ? null : branch, match.Groups["message"].Value);
    }

    [GeneratedRegex(@"^(?:WIP on|On) (?<branch>.+?): (?<message>.*)$", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex Subject();
}
