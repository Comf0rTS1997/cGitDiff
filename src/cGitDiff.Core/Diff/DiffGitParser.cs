using System.Globalization;

namespace cGitDiff.Core.Diff;

/// <summary>Parses the unified diff `git diff` prints into one FileDiff per file; it reads bytes and never throws on odd input.</summary>
public static class DiffGitParser
{
    private const int HunkHeaderRangeCount = 2;
    private const char RangeSeparator = ',';

    /// <summary>Parses the whole output, which may hold any number of files.</summary>
    public static IReadOnlyList<DiffFile> Parse(ReadOnlySpan<byte> output)
    {
        var files = new List<DiffFile>();
        var reader = new DiffLineReader(output);
        DiffGitHeaderBuilder? header = null;
        DiffGitHunkBuilder? hunk = null;

        while (reader.TryRead(out ReadOnlySpan<byte> line))
        {
            if (hunk is not null && hunk.TryAdd(line))
            {
                continue;
            }

            CloseHunk(header, ref hunk);

            if (line.StartsWith("diff --git "u8))
            {
                CloseFile(header, files);
                header = new DiffGitHeaderBuilder(line["diff --git "u8.Length..], DiffText.Decode(line));
            }
            else if (header is not null)
            {
                hunk = line.StartsWith("@@ "u8) ? StartHunk(line) : AddHeaderLine(header, line);
            }
        }

        CloseHunk(header, ref hunk);
        CloseFile(header, files);
        return files;
    }

    private static DiffGitHunkBuilder? AddHeaderLine(DiffGitHeaderBuilder header, ReadOnlySpan<byte> line)
    {
        header.AddHeaderLine(line);
        return null;
    }

    private static void CloseHunk(DiffGitHeaderBuilder? header, ref DiffGitHunkBuilder? hunk)
    {
        if (hunk is not null && header is not null)
        {
            header.AddHunk(hunk.Build(), hunk.HasInvalidEncoding);
        }

        hunk = null;
    }

    private static void CloseFile(DiffGitHeaderBuilder? header, List<DiffFile> files)
    {
        if (header is not null)
        {
            files.Add(header.Build());
        }
    }

    private static DiffGitHunkBuilder? StartHunk(ReadOnlySpan<byte> line)
    {
        // "@@ -a[,b] +c[,d] @@ text": a missing count means one line.
        ReadOnlySpan<byte> rest = line["@@ "u8.Length..];
        int close = rest.IndexOf(" @@"u8);

        if (close < 0)
        {
            return null;
        }

        string ranges = DiffText.Decode(rest[..close]);
        string[] parts = ranges.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length != HunkHeaderRangeCount
            || !TryParseRange(parts[0], '-', out int oldStart, out int oldCount)
            || !TryParseRange(parts[1], '+', out int newStart, out int newCount))
        {
            return null;
        }

        ReadOnlySpan<byte> tail = rest[(close + " @@"u8.Length)..];
        string headerText = tail.IsEmpty ? string.Empty : DiffText.Decode(tail).TrimStart();
        return new DiffGitHunkBuilder(oldStart, oldCount, newStart, newCount, headerText);
    }

    private static bool TryParseRange(string text, char sign, out int start, out int count)
    {
        start = 0;
        count = 1;

        if (text.Length < 2 || text[0] != sign)
        {
            return false;
        }

        string[] numbers = text[1..].Split(RangeSeparator);

        if (!int.TryParse(numbers[0], NumberStyles.None, CultureInfo.InvariantCulture, out start))
        {
            return false;
        }

        return numbers.Length == 1 || int.TryParse(numbers[1], NumberStyles.None, CultureInfo.InvariantCulture, out count);
    }
}
