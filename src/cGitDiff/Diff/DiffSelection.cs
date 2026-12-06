using cGitDiff.Core.Diff;

namespace cGitDiff.Diff;

/// <summary>The change lines picked for line staging; all of them lie in one hunk, so one patch covers the selection.</summary>
public sealed class DiffSelection
{
    private readonly HashSet<int> lines;

    private DiffSelection(int hunkIndex, HashSet<int> lines, int anchor)
    {
        HunkIndex = hunkIndex;
        this.lines = lines;
        Anchor = anchor;
    }

    public static DiffSelection Empty { get; } = new(-1, [], -1);

    public int HunkIndex { get; }

    /// <summary>The line the next range selection starts from.</summary>
    public int Anchor { get; }

    public IReadOnlySet<int> Lines => lines;

    public int Count => lines.Count;

    public bool IsEmpty => lines.Count == 0;

    public bool Contains(int hunkIndex, int lineIndex)
    {
        return hunkIndex == HunkIndex && lines.Contains(lineIndex);
    }

    /// <summary>Flips one line; a line of another hunk starts a new selection.</summary>
    public DiffSelection Toggle(int hunkIndex, int lineIndex)
    {
        var next = hunkIndex == HunkIndex ? new HashSet<int>(lines) : [];

        if (!next.Remove(lineIndex))
        {
            next.Add(lineIndex);
        }

        return next.Count == 0 ? Empty : new DiffSelection(hunkIndex, next, lineIndex);
    }

    /// <summary>Selects every change line between the anchor and this line of the same hunk.</summary>
    public DiffSelection ExtendTo(DiffHunk hunk, int hunkIndex, int lineIndex)
    {
        if (hunkIndex != HunkIndex || Anchor < 0)
        {
            return Toggle(hunkIndex, lineIndex);
        }

        var next = new HashSet<int>(lines);

        for (int i = Math.Min(Anchor, lineIndex); i <= Math.Max(Anchor, lineIndex); i++)
        {
            if (hunk.Lines[i].Kind is DiffLineKind.Added or DiffLineKind.Removed)
            {
                next.Add(i);
            }
        }

        return new DiffSelection(hunkIndex, next, Anchor);
    }
}
