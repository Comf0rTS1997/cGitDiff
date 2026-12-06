namespace cGitDiff.Core.Diff;

/// <summary>How the two sides of one split-view row relate.</summary>
public enum DiffSplitRowKind
{
    Context,
    Changed,
    Removed,
    Added,
    Marker,
}

/// <summary>One split-view row; the indexes point into the hunk's lines and are -1 on a side that shows a filler.</summary>
public readonly record struct DiffSplitRow(DiffSplitRowKind Kind, int LeftIndex, int RightIndex);

/// <summary>Lays the lines of a hunk out as split-view rows: runs of removed and added lines are paired, and the shorter side gets fillers.</summary>
public static class DiffAlignment
{
    private const int NoLine = -1;

    public static DiffSplitRow[] Align(DiffHunk hunk)
    {
        DiffLine[] lines = hunk.Lines;
        var rows = new List<DiffSplitRow>(lines.Length);
        var removed = new List<int>();
        var added = new List<int>();
        var markers = new List<DiffSplitRow>();

        for (int i = 0; i < lines.Length; i++)
        {
            switch (lines[i].Kind)
            {
                case DiffLineKind.Removed:
                    removed.Add(i);
                    break;
                case DiffLineKind.Added:
                    added.Add(i);
                    break;
                case DiffLineKind.NoNewline:
                    AddMarker(lines, i, removed, added, markers, rows);
                    break;
                default:
                    FlushRun(rows, removed, added, markers);
                    rows.Add(new DiffSplitRow(DiffSplitRowKind.Context, i, i));
                    break;
            }
        }

        FlushRun(rows, removed, added, markers);
        return rows.ToArray();
    }

    private static void AddMarker(DiffLine[] lines, int index, List<int> removed, List<int> added, List<DiffSplitRow> markers, List<DiffSplitRow> rows)
    {
        bool inRun = removed.Count > 0 || added.Count > 0;

        if (!inRun)
        {
            rows.Add(new DiffSplitRow(DiffSplitRowKind.Marker, index, index));
            return;
        }

        // The marker belongs to the side of the line before it.
        bool followsAdded = index > 0 && lines[index - 1].Kind == DiffLineKind.Added;
        markers.Add(followsAdded
            ? new DiffSplitRow(DiffSplitRowKind.Marker, NoLine, index)
            : new DiffSplitRow(DiffSplitRowKind.Marker, index, NoLine));
    }

    private static void FlushRun(List<DiffSplitRow> rows, List<int> removed, List<int> added, List<DiffSplitRow> markers)
    {
        int paired = Math.Min(removed.Count, added.Count);

        for (int i = 0; i < paired; i++)
        {
            rows.Add(new DiffSplitRow(DiffSplitRowKind.Changed, removed[i], added[i]));
        }

        for (int i = paired; i < removed.Count; i++)
        {
            rows.Add(new DiffSplitRow(DiffSplitRowKind.Removed, removed[i], NoLine));
        }

        for (int i = paired; i < added.Count; i++)
        {
            rows.Add(new DiffSplitRow(DiffSplitRowKind.Added, NoLine, added[i]));
        }

        rows.AddRange(markers);
        removed.Clear();
        added.Clear();
        markers.Clear();
    }
}
