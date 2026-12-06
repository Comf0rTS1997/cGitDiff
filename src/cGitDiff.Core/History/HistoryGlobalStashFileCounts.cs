using System.Text;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

/// <summary>Reads the output of one stash listing with file names into the number of files each stash changed.</summary>
public static class HistoryGlobalStashFileCounts
{
    private const byte EntryMarker = 0x01;
    private const byte LineEnd = (byte)'\n';

    public static IEnumerable<(GitObjectId Id, int Count)> Parse(ReadOnlySpan<byte> stdout)
    {
        var counts = new List<(GitObjectId, int)>();
        GitObjectId current = default;
        int files = 0;
        bool inEntry = false;

        foreach (Range range in Lines(stdout))
        {
            ReadOnlySpan<byte> line = stdout[range];

            if (line.IsEmpty)
            {
                continue;
            }

            if (line[0] == EntryMarker)
            {
                if (inEntry)
                {
                    counts.Add((current, files));
                }

                current = GitObjectId.Parse(Encoding.ASCII.GetString(line[1..]));
                files = 0;
                inEntry = true;
                continue;
            }

            files++;
        }

        if (inEntry)
        {
            counts.Add((current, files));
        }

        return counts;
    }

    private static List<Range> Lines(ReadOnlySpan<byte> stdout)
    {
        var ranges = new List<Range>();
        int start = 0;

        for (int i = 0; i < stdout.Length; i++)
        {
            if (stdout[i] == LineEnd)
            {
                ranges.Add(start..i);
                start = i + 1;
            }
        }

        if (start < stdout.Length)
        {
            ranges.Add(start..stdout.Length);
        }

        return ranges;
    }
}
