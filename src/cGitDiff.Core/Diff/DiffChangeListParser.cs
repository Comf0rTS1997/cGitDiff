using System.Globalization;

namespace cGitDiff.Core.Diff;

/// <summary>One file of a change list plus the blob ids of its two sides, which are all zeros for a side that is absent or on disk.</summary>
internal sealed record DiffChangeEntry(DiffFileChange Change, string OldBlob, string NewBlob);

/// <summary>Parses `diff --raw --numstat -z --no-abbrev` output: the raw entries first, then the numstat entries in the same order.</summary>
internal static class DiffChangeListParser
{
    private const byte NulSeparator = 0;
    private const byte TabSeparator = (byte)'\t';
    private const int RawFieldCount = 5;
    private const string BinaryCount = "-";

    private sealed record RawEntry(string OldBlob, string NewBlob, char Status, string Path, string? OldPath);

    private readonly record struct NumStat(int? Additions, int? Deletions, bool IsBinary);

    public static IReadOnlyList<DiffChangeEntry> Parse(ReadOnlySpan<byte> output)
    {
        List<string> fields = SplitFields(output);
        var raws = new List<RawEntry>();
        int index = 0;

        while (index < fields.Count && fields[index].StartsWith(':'))
        {
            RawEntry? raw = ReadRaw(fields, ref index);

            if (raw is null)
            {
                break;
            }

            raws.Add(raw);
        }

        List<NumStat> stats = ReadNumStats(fields, index);
        var entries = new List<DiffChangeEntry>(raws.Count);

        for (int i = 0; i < raws.Count; i++)
        {
            NumStat stat = i < stats.Count ? stats[i] : default;
            entries.Add(ToEntry(raws[i], stat));
        }

        return entries;
    }

    private static List<string> SplitFields(ReadOnlySpan<byte> output)
    {
        var fields = new List<string>();

        while (!output.IsEmpty)
        {
            int index = output.IndexOf(NulSeparator);
            ReadOnlySpan<byte> field = index < 0 ? output : output[..index];
            fields.Add(DiffText.Decode(field));
            output = index < 0 ? default : output[(index + 1)..];
        }

        return fields;
    }

    private static RawEntry? ReadRaw(List<string> fields, ref int index)
    {
        string[] parts = fields[index][1..].Split(' ');

        if (parts.Length < RawFieldCount || parts[RawFieldCount - 1].Length == 0)
        {
            return null;
        }

        char status = parts[RawFieldCount - 1][0];
        bool hasTwoPaths = status is 'R' or 'C';
        int pathCount = hasTwoPaths ? 2 : 1;

        if (index + pathCount >= fields.Count)
        {
            return null;
        }

        string first = fields[index + 1];
        string path = hasTwoPaths ? fields[index + 2] : first;
        index += 1 + pathCount;
        return new RawEntry(parts[2], parts[3], status, path, hasTwoPaths ? first : null);
    }

    private static List<NumStat> ReadNumStats(List<string> fields, int index)
    {
        var stats = new List<NumStat>();

        while (index < fields.Count)
        {
            string field = fields[index];
            string[] parts = field.Split((char)TabSeparator, 3);

            if (parts.Length < 3)
            {
                break;
            }

            // A rename or copy leaves the path empty and gives both names as the next two fields.
            index += parts[2].Length == 0 ? 3 : 1;
            stats.Add(ParseNumStat(parts[0], parts[1]));
        }

        return stats;
    }

    private static NumStat ParseNumStat(string additions, string deletions)
    {
        if (additions == BinaryCount || deletions == BinaryCount)
        {
            return new NumStat(null, null, true);
        }

        bool parsedAdditions = int.TryParse(additions, NumberStyles.None, CultureInfo.InvariantCulture, out int added);
        bool parsedDeletions = int.TryParse(deletions, NumberStyles.None, CultureInfo.InvariantCulture, out int deleted);
        return new NumStat(parsedAdditions ? added : null, parsedDeletions ? deleted : null, false);
    }

    private static DiffChangeEntry ToEntry(RawEntry raw, NumStat stat)
    {
        var change = new DiffFileChange(raw.Path, raw.OldPath, ToStatus(raw.Status), stat.IsBinary, null, null, stat.Additions, stat.Deletions);
        return new DiffChangeEntry(change, raw.OldBlob, raw.NewBlob);
    }

    private static DiffFileChangeStatus ToStatus(char status)
    {
        return status switch
        {
            'A' => DiffFileChangeStatus.Added,
            'D' => DiffFileChangeStatus.Deleted,
            'R' => DiffFileChangeStatus.Renamed,
            'C' => DiffFileChangeStatus.Copied,
            'T' => DiffFileChangeStatus.TypeChanged,
            'U' => DiffFileChangeStatus.Unmerged,
            _ => DiffFileChangeStatus.Modified,
        };
    }
}
