namespace cGitDiff.Diff;

/// <summary>Turns the changed rows of a document into the runs the overview ruler draws and the F7 stops.</summary>
public static class DiffRulerMarks
{
    public static IReadOnlyList<DiffRulerMark> Compute(DiffPaneModel primary, DiffPaneModel? secondary)
    {
        var marks = new List<DiffRulerMark>();
        int rowCount = primary.Rows.Length;
        int index = 0;

        while (index < rowCount)
        {
            if (!IsChanged(primary, secondary, index))
            {
                index++;
                continue;
            }

            int start = index;
            bool hasAdded = false;
            bool hasRemoved = false;

            while (index < rowCount && IsChanged(primary, secondary, index))
            {
                hasAdded |= HasChange(primary, secondary, index, DiffRowChange.Added);
                hasRemoved |= HasChange(primary, secondary, index, DiffRowChange.Removed);
                index++;
            }

            marks.Add(new DiffRulerMark(start, index - start, KindOf(hasAdded, hasRemoved)));
        }

        return marks;
    }

    private static bool IsChanged(DiffPaneModel primary, DiffPaneModel? secondary, int row)
    {
        return primary.Rows[row].IsChange || (secondary?.Rows[row].IsChange ?? false);
    }

    private static bool HasChange(DiffPaneModel primary, DiffPaneModel? secondary, int row, DiffRowChange change)
    {
        return (primary.Rows[row].IsChange && primary.Rows[row].Change == change)
            || (secondary is not null && secondary.Rows[row].IsChange && secondary.Rows[row].Change == change);
    }

    private static DiffRulerKind KindOf(bool hasAdded, bool hasRemoved)
    {
        if (hasAdded && hasRemoved)
        {
            return DiffRulerKind.Modified;
        }

        return hasAdded ? DiffRulerKind.Added : DiffRulerKind.Removed;
    }
}
