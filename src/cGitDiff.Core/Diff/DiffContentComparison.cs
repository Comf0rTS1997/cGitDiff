namespace cGitDiff.Core.Diff;

/// <summary>Tells whether two reads of a file diff say the same thing, so a view can keep what the user was doing when a refresh brings nothing new.</summary>
public static class DiffContentComparison
{
    public static bool HaveSameContent(DiffFile first, DiffFile second)
    {
        return ReferenceEquals(first, second) || (HaveSameHeader(first, second) && HaveSameHunks(first.Hunks, second.Hunks));
    }

    private static bool HaveSameHeader(DiffFile first, DiffFile second)
    {
        return first.Path == second.Path
            && first.OldPath == second.OldPath
            && first.Status == second.Status
            && first.OldMode == second.OldMode
            && first.NewMode == second.NewMode
            && first.IsBinary == second.IsBinary
            && first.IsEolOnly == second.IsEolOnly
            && first.IsEncodingOnly == second.IsEncodingOnly
            && first.IsLfsPointer == second.IsLfsPointer
            && first.IsLfsContentMissing == second.IsLfsContentMissing
            && first.HasInvalidEncoding == second.HasInvalidEncoding
            && first.OldSize == second.OldSize
            && first.NewSize == second.NewSize
            && first.RawHeader == second.RawHeader;
    }

    private static bool HaveSameHunks(DiffHunk[] first, DiffHunk[] second)
    {
        if (first.Length != second.Length)
        {
            return false;
        }

        for (int i = 0; i < first.Length; i++)
        {
            if (!HaveSameHunk(first[i], second[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>True when two hunks start at the same lines and hold the same lines, so an index into one is valid in the other.</summary>
    public static bool HaveSameHunk(DiffHunk first, DiffHunk second)
    {
        return first.OldStart == second.OldStart
            && first.OldCount == second.OldCount
            && first.NewStart == second.NewStart
            && first.NewCount == second.NewCount
            && first.HeaderText == second.HeaderText
            && first.Lines.AsSpan().SequenceEqual(second.Lines);
    }
}
