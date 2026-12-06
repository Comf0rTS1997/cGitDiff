namespace cGitDiff.Diff;

/// <summary>Finds, in a rebuilt pane, the row that shows what a row of the old pane showed, so a view keeps its place when rows come or go above it.</summary>
public static class DiffRowAnchor
{
    private const int LookBackRows = 20;
    private const int KindShift = 32;

    private enum KeyKind
    {
        Header,
        NewLine,
        OldLine,
        Region,
        CollapsedRegion,
    }

    // What a row of the old pane looks for in the new one, and what stands in for it when that is not there.
    private readonly record struct Wanted(RowKey? Exact, RowKey? Fallback);

    private readonly record struct RowKey(KeyKind Kind, int Number)
    {
        public long Packed => ((long)Kind << KindShift) | (uint)Number;
    }

    /// <summary>The row of the next pane for a row of the previous one; when that row has no counterpart, the nearest one above it that has, or null.</summary>
    public static int? Find(DiffPaneModel previous, int previousRow, DiffPaneModel next)
    {
        List<Wanted> candidates = [];

        for (int row = Math.Min(previousRow, previous.Rows.Length - 1); row >= 0 && row > previousRow - LookBackRows; row--)
        {
            candidates.Add(WantedBy(in previous.Rows[row]));
        }

        FirstRows firstRows = FirstRowsOf(next, candidates);

        foreach (Wanted candidate in candidates)
        {
            int? found = firstRows.IndexOf(candidate.Exact) ?? firstRows.IndexOf(candidate.Fallback);

            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static Wanted WantedBy(in DiffRow row)
    {
        return row.Kind switch
        {
            DiffRowKind.HunkHeader => new Wanted(new RowKey(KeyKind.Header, row.HunkIndex), null),
            DiffRowKind.Code => new Wanted(LineKeyOf(row), IsRevealedLine(row) ? new RowKey(KeyKind.CollapsedRegion, row.HunkIndex) : null),
            DiffRowKind.Gap => new Wanted(new RowKey(KeyKind.Region, row.HunkIndex), null),
            _ => new Wanted(null, null),
        };
    }

    // A line is known by its new number, or by its old one when it only exists on the old side.
    private static RowKey LineKeyOf(in DiffRow row)
    {
        return row.NewLineNumber > 0 ? new RowKey(KeyKind.NewLine, row.NewLineNumber) : new RowKey(KeyKind.OldLine, row.OldLineNumber);
    }

    // One pass over the new pane; it stops once the nearest old row has its exact match, because nothing can beat that.
    private static FirstRows FirstRowsOf(DiffPaneModel next, List<Wanted> candidates)
    {
        var firstRows = new FirstRows(candidates.Count > 0 ? candidates[0].Exact : null);

        foreach (Wanted candidate in candidates)
        {
            firstRows.Want(candidate.Exact);
            firstRows.Want(candidate.Fallback);
        }

        for (int i = 0; i < next.Rows.Length && !firstRows.HasNearest; i++)
        {
            Record(in next.Rows[i], i, firstRows);
        }

        return firstRows;
    }

    // A collapsed region comes back as its first revealed line, or as itself when it is still collapsed.
    private static void Record(in DiffRow row, int index, FirstRows firstRows)
    {
        switch (row.Kind)
        {
            case DiffRowKind.HunkHeader:
                firstRows.Note(new RowKey(KeyKind.Header, row.HunkIndex), index);
                break;
            case DiffRowKind.Code:
                firstRows.Note(LineKeyOf(row), index);

                if (IsRevealedLine(row))
                {
                    firstRows.Note(new RowKey(KeyKind.Region, row.HunkIndex), index);
                }

                break;
            case DiffRowKind.Gap:
                firstRows.Note(new RowKey(KeyKind.Region, row.HunkIndex), index);
                firstRows.Note(new RowKey(KeyKind.CollapsedRegion, row.HunkIndex), index);
                break;
        }
    }

    private static bool IsRevealedLine(in DiffRow row)
    {
        return row.Kind == DiffRowKind.Code && row.LineIndex == DiffRow.None;
    }

    // The first row that shows each key the old rows look for; a range per kind of key turns most rows of a long file away before any hashing.
    private sealed class FirstRows
    {
        private readonly HashSet<long> wanted = [];
        private readonly Dictionary<long, int> firstAt = [];
        private readonly int[] lowest = Enumerable.Repeat(int.MaxValue, Enum.GetValues<KeyKind>().Length).ToArray();
        private readonly int[] highest = Enumerable.Repeat(int.MinValue, Enum.GetValues<KeyKind>().Length).ToArray();
        private readonly long? nearest;

        public FirstRows(RowKey? nearest)
        {
            this.nearest = nearest?.Packed;
        }

        /// <summary>True once the exact row of the nearest old row is known.</summary>
        public bool HasNearest { get; private set; }

        public void Want(RowKey? key)
        {
            if (key is not { } value)
            {
                return;
            }

            wanted.Add(value.Packed);
            lowest[(int)value.Kind] = Math.Min(lowest[(int)value.Kind], value.Number);
            highest[(int)value.Kind] = Math.Max(highest[(int)value.Kind], value.Number);
        }

        public void Note(RowKey key, int index)
        {
            int kind = (int)key.Kind;

            if (key.Number >= lowest[kind] && key.Number <= highest[kind] && wanted.Contains(key.Packed) && firstAt.TryAdd(key.Packed, index) && key.Packed == nearest)
            {
                HasNearest = true;
            }
        }

        public int? IndexOf(RowKey? key)
        {
            return key is { } value && firstAt.TryGetValue(value.Packed, out int index) ? index : null;
        }
    }
}
