using cGitDiff.Core.Diff;

namespace cGitDiff.Diff;

/// <summary>A collapsed region between hunks: where it starts on both sides and how many lines it hides; Count is Unknown for the lines after the last hunk until the file length is known.</summary>
public readonly record struct DiffGap(int Index, int OldFirst, int NewFirst, int Count)
{
    public const int Unknown = -1;

    public bool IsKnown => Count != Unknown;
}

/// <summary>Works out the unchanged regions a file diff leaves out, from the hunk numbers alone.</summary>
public static class DiffGapGeometry
{
    /// <summary>One gap before each hunk and one after the last; totalNewLines is the length of the new file, or null when not known.</summary>
    public static DiffGap[] Compute(DiffHunk[] hunks, int? totalNewLines)
    {
        if (hunks.Length == 0)
        {
            return [];
        }

        var gaps = new DiffGap[hunks.Length + 1];

        for (int i = 0; i < hunks.Length; i++)
        {
            int oldFirst = i == 0 ? 1 : EndOld(hunks[i - 1]);
            int newFirst = i == 0 ? 1 : EndNew(hunks[i - 1]);
            gaps[i] = new DiffGap(i, oldFirst, newFirst, Math.Max(0, FirstNew(hunks[i]) - newFirst));
        }

        DiffHunk last = hunks[^1];
        int trailingCount = totalNewLines is null ? DiffGap.Unknown : Math.Max(0, totalNewLines.Value - EndNew(last) + 1);
        gaps[hunks.Length] = new DiffGap(hunks.Length, EndOld(last), EndNew(last), trailingCount);
        return gaps;
    }

    private static int FirstOld(DiffHunk hunk)
    {
        return hunk.OldCount == 0 ? hunk.OldStart + 1 : hunk.OldStart;
    }

    private static int FirstNew(DiffHunk hunk)
    {
        return hunk.NewCount == 0 ? hunk.NewStart + 1 : hunk.NewStart;
    }

    private static int EndOld(DiffHunk hunk)
    {
        return FirstOld(hunk) + hunk.OldCount;
    }

    private static int EndNew(DiffHunk hunk)
    {
        return FirstNew(hunk) + hunk.NewCount;
    }
}
