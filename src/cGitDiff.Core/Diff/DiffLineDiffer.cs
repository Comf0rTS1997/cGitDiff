namespace cGitDiff.Core.Diff;

/// <summary>Diffs two texts in process, for content git cannot diff itself such as LFS objects; hunks look like git's.</summary>
internal static class DiffLineDiffer
{
    private const int MaxEditDistance = 4000;
    private const string NoNewlineText = "\\ No newline at end of file";

    private readonly record struct Op(DiffLineKind Kind, int OldIndex, int NewIndex);

    public static DiffHunk[] Diff(DiffTextLines oldText, DiffTextLines newText, DiffOptions options)
    {
        int[] oldIds = new int[oldText.Lines.Length];
        int[] newIds = new int[newText.Lines.Length];
        AssignIds(oldText, newText, options.Whitespace, oldIds, newIds);
        DiffEditScript script = DiffMyers.Compute(oldIds, newIds, MaxEditDistance);
        List<Op> ops = Walk(script, oldIds.Length, newIds.Length);
        return BuildHunks(ops, oldText, newText, options.ContextLines);
    }

    private static void AssignIds(DiffTextLines oldText, DiffTextLines newText, DiffWhitespaceMode mode, int[] oldIds, int[] newIds)
    {
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        Fill(oldText, mode, ids, oldIds);
        Fill(newText, mode, ids, newIds);
    }

    private static void Fill(DiffTextLines text, DiffWhitespaceMode mode, Dictionary<string, int> ids, int[] target)
    {
        for (int i = 0; i < target.Length; i++)
        {
            bool lastWithoutNewline = i == target.Length - 1 && !text.EndsWithNewline;
            string key = DiffWhitespace.Normalize(text.Lines[i], mode) + (lastWithoutNewline ? "\0" : string.Empty);

            if (!ids.TryGetValue(key, out int id))
            {
                id = ids.Count;
                ids[key] = id;
            }

            target[i] = id;
        }
    }

    private static List<Op> Walk(DiffEditScript script, int oldCount, int newCount)
    {
        var ops = new List<Op>(Math.Max(oldCount, newCount));
        int i = 0;
        int j = 0;

        while (i < oldCount || j < newCount)
        {
            while (i < oldCount && script.Deleted[i])
            {
                ops.Add(new Op(DiffLineKind.Removed, i++, -1));
            }

            while (j < newCount && script.Inserted[j])
            {
                ops.Add(new Op(DiffLineKind.Added, -1, j++));
            }

            if (i < oldCount && j < newCount)
            {
                ops.Add(new Op(DiffLineKind.Context, i++, j++));
            }
        }

        return ops;
    }

    private static DiffHunk[] BuildHunks(List<Op> ops, DiffTextLines oldText, DiffTextLines newText, int contextLines)
    {
        var hunks = new List<DiffHunk>();
        int index = 0;

        while (TryFindChange(ops, index, out int firstChange))
        {
            int start = contextLines == DiffOptions.FullFileContext ? 0 : Math.Max(index, firstChange - contextLines);
            int end = FindHunkEnd(ops, firstChange, contextLines);
            hunks.Add(MakeHunk(ops, start, end, oldText, newText));
            index = end;
        }

        return hunks.ToArray();
    }

    private static bool TryFindChange(List<Op> ops, int from, out int index)
    {
        for (index = from; index < ops.Count; index++)
        {
            if (ops[index].Kind != DiffLineKind.Context)
            {
                return true;
            }
        }

        return false;
    }

    private static int FindHunkEnd(List<Op> ops, int firstChange, int contextLines)
    {
        if (contextLines == DiffOptions.FullFileContext)
        {
            return ops.Count;
        }

        int lastChange = firstChange;

        while (true)
        {
            int next = lastChange + 1;

            while (next < ops.Count && ops[next].Kind == DiffLineKind.Context)
            {
                next++;
            }

            if (next >= ops.Count || next - lastChange - 1 > 2 * contextLines)
            {
                break;
            }

            lastChange = next;
        }

        return Math.Min(ops.Count, lastChange + 1 + contextLines);
    }

    private static DiffHunk MakeHunk(List<Op> ops, int start, int end, DiffTextLines oldText, DiffTextLines newText)
    {
        var lines = new List<DiffLine>(end - start);
        int oldCount = 0;
        int newCount = 0;
        int oldStart = FirstNumber(ops, start, end, true, oldText.Lines.Length);
        int newStart = FirstNumber(ops, start, end, false, newText.Lines.Length);

        for (int i = start; i < end; i++)
        {
            Op op = ops[i];
            AppendLine(lines, op, oldText, newText);

            if (op.Kind != DiffLineKind.Added)
            {
                oldCount++;
            }

            if (op.Kind != DiffLineKind.Removed)
            {
                newCount++;
            }

            AppendMarkerIfLast(lines, op, oldText, newText);
        }

        return new DiffHunk(oldCount == 0 ? oldStart - 1 : oldStart, oldCount, newCount == 0 ? newStart - 1 : newStart, newCount, string.Empty, lines.ToArray());
    }

    private static int FirstNumber(List<Op> ops, int start, int end, bool oldSide, int total)
    {
        for (int i = start; i < end; i++)
        {
            int index = oldSide ? ops[i].OldIndex : ops[i].NewIndex;

            if (index >= 0)
            {
                return index + 1;
            }
        }

        return NextNumber(ops, end, oldSide, total);
    }

    private static int NextNumber(List<Op> ops, int from, bool oldSide, int total)
    {
        for (int i = from; i < ops.Count; i++)
        {
            int index = oldSide ? ops[i].OldIndex : ops[i].NewIndex;

            if (index >= 0)
            {
                return index + 1;
            }
        }

        return total + 1;
    }

    private static void AppendLine(List<DiffLine> lines, Op op, DiffTextLines oldText, DiffTextLines newText)
    {
        switch (op.Kind)
        {
            case DiffLineKind.Added:
                lines.Add(new DiffLine(DiffLineKind.Added, 0, op.NewIndex + 1, newText.Lines[op.NewIndex]));
                break;
            case DiffLineKind.Removed:
                lines.Add(new DiffLine(DiffLineKind.Removed, op.OldIndex + 1, 0, oldText.Lines[op.OldIndex]));
                break;
            default:
                lines.Add(new DiffLine(DiffLineKind.Context, op.OldIndex + 1, op.NewIndex + 1, newText.Lines[op.NewIndex]));
                break;
        }
    }

    private static void AppendMarkerIfLast(List<DiffLine> lines, Op op, DiffTextLines oldText, DiffTextLines newText)
    {
        bool oldIsLast = op.OldIndex >= 0 && op.OldIndex == oldText.Lines.Length - 1 && !oldText.EndsWithNewline;
        bool newIsLast = op.NewIndex >= 0 && op.NewIndex == newText.Lines.Length - 1 && !newText.EndsWithNewline;

        if (op.Kind == DiffLineKind.Removed ? oldIsLast : newIsLast)
        {
            lines.Add(new DiffLine(DiffLineKind.NoNewline, 0, 0, NoNewlineText));
        }
    }
}
