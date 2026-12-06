using System.Collections.Immutable;
using System.Text;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

/// <summary>Parses the records of the history format into headers, interning names so 100k commits share a few hundred strings.</summary>
public sealed class HistoryLogParser
{
    private const byte ParentSeparator = (byte)' ';

    private readonly HistoryTextInterner names;

    public HistoryLogParser(HistoryTextInterner names)
    {
        this.names = names;
    }

    /// <summary>Parses one record; returns null for a record that is not a commit, such as a stray blank line.</summary>
    public HistoryCommitHeader? TryParse(ReadOnlySpan<byte> record)
    {
        ReadOnlySpan<byte> rest = record;
        return TryParseHeader(ref rest);
    }

    /// <summary>Parses the header fields at the start of the text and leaves what follows the subject in rest.</summary>
    internal HistoryCommitHeader? TryParseHeader(ref ReadOnlySpan<byte> rest)
    {
        byte separator = SeparatorOf(rest);

        if (!GitObjectId.TryParse(NextField(ref rest, separator), out GitObjectId id))
        {
            return null;
        }

        ImmutableArray<GitObjectId> parents = ParseParents(NextField(ref rest, separator));
        string authorName = names.Intern(NextField(ref rest, separator));
        string authorEmail = names.Intern(NextField(ref rest, separator));
        long authorTime = ParseUnixTime(NextField(ref rest, separator));
        string committerName = names.Intern(NextField(ref rest, separator));
        string committerEmail = names.Intern(NextField(ref rest, separator));
        long committerTime = ParseUnixTime(NextField(ref rest, separator));
        string subject = ParseSubject(ref rest, separator);
        return new HistoryCommitHeader(id, parents, authorName, authorEmail, committerName, committerEmail, authorTime, committerTime, subject);
    }

    internal static ReadOnlySpan<byte> NextField(ref ReadOnlySpan<byte> rest, byte separator)
    {
        int index = rest.IndexOf(separator);

        if (index < 0)
        {
            ReadOnlySpan<byte> last = rest;
            rest = default;
            return last;
        }

        ReadOnlySpan<byte> field = rest[..index];
        rest = rest[(index + 1)..];
        return field;
    }

    private static byte SeparatorOf(ReadOnlySpan<byte> text)
    {
        int index = text.IndexOfAny(HistoryLogFormat.FieldSeparator, HistoryLogFormat.LegacyFieldSeparator);
        return index < 0 ? HistoryLogFormat.FieldSeparator : text[index];
    }

    private static string ParseSubject(ref ReadOnlySpan<byte> rest, byte separator)
    {
        if (separator != HistoryLogFormat.LegacyFieldSeparator)
        {
            return Encoding.UTF8.GetString(NextField(ref rest, separator));
        }

        string subject = Encoding.UTF8.GetString(rest);
        rest = default;
        return subject;
    }

    internal static long ParseUnixTime(ReadOnlySpan<byte> text)
    {
        return long.TryParse(text, out long value) ? value : 0;
    }

    private static ImmutableArray<GitObjectId> ParseParents(ReadOnlySpan<byte> text)
    {
        if (text.IsEmpty)
        {
            return [];
        }

        ImmutableArray<GitObjectId>.Builder builder = ImmutableArray.CreateBuilder<GitObjectId>(CountParents(text));
        ReadOnlySpan<byte> rest = text;

        while (!rest.IsEmpty)
        {
            int index = rest.IndexOf(ParentSeparator);
            ReadOnlySpan<byte> token = index < 0 ? rest : rest[..index];
            rest = index < 0 ? default : rest[(index + 1)..];

            if (GitObjectId.TryParse(token, out GitObjectId parent))
            {
                builder.Add(parent);
            }
        }

        return builder.DrainToImmutable();
    }

    private static int CountParents(ReadOnlySpan<byte> text)
    {
        return text.Count(ParentSeparator) + 1;
    }
}
