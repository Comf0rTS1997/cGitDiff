namespace cGitDiff.Core.Diff;

/// <summary>Finds out whether the only changes of a file are line endings or a byte order mark.</summary>
internal static class DiffEolProbe
{
    private const char CarriageReturn = '\r';
    private const char ByteOrderMark = '﻿';

    public readonly record struct Outcome(bool IsEolOnly, bool IsEncodingOnly);

    public static Outcome Examine(DiffHunk[] hunks)
    {
        var tally = new Tally();

        foreach (DiffHunk hunk in hunks)
        {
            if (!ExamineHunk(hunk.Lines, ref tally))
            {
                return default;
            }
        }

        return new Outcome(tally.CarriageReturnDifferences > 0 && tally.MarkDifferences == 0, tally.MarkDifferences > 0);
    }

    private static bool ExamineHunk(DiffLine[] lines, ref Tally tally)
    {
        int index = 0;

        while (index < lines.Length)
        {
            if (lines[index].Kind is DiffLineKind.Context or DiffLineKind.NoNewline)
            {
                index++;
                continue;
            }

            int removedStart = index;
            int removedEnd = SkipKind(lines, index, DiffLineKind.Removed);
            int addedEnd = SkipKind(lines, removedEnd, DiffLineKind.Added);

            if (!PairsMatch(lines, removedStart, removedEnd, addedEnd, ref tally))
            {
                return false;
            }

            index = addedEnd;
        }

        return true;
    }

    private static int SkipKind(DiffLine[] lines, int index, DiffLineKind kind)
    {
        while (index < lines.Length && (lines[index].Kind == kind || lines[index].Kind == DiffLineKind.NoNewline))
        {
            index++;
        }

        return index;
    }

    private static bool PairsMatch(DiffLine[] lines, int removedStart, int removedEnd, int addedEnd, ref Tally tally)
    {
        List<string> removed = Texts(lines, removedStart, removedEnd, DiffLineKind.Removed);
        List<string> added = Texts(lines, removedEnd, addedEnd, DiffLineKind.Added);

        if (removed.Count != added.Count || removed.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < removed.Count; i++)
        {
            if (!SameAfterNormalizing(removed[i], added[i], ref tally))
            {
                return false;
            }
        }

        return true;
    }

    private static List<string> Texts(DiffLine[] lines, int start, int end, DiffLineKind kind)
    {
        var texts = new List<string>(end - start);

        for (int i = start; i < end; i++)
        {
            if (lines[i].Kind == kind)
            {
                texts.Add(lines[i].Text);
            }
        }

        return texts;
    }

    private static bool SameAfterNormalizing(string removed, string added, ref Tally tally)
    {
        string removedBody = StripMark(StripCarriageReturn(removed));
        string addedBody = StripMark(StripCarriageReturn(added));

        if (!string.Equals(removedBody, addedBody, StringComparison.Ordinal))
        {
            return false;
        }

        if (HasMark(removed) != HasMark(added))
        {
            tally.MarkDifferences++;
        }
        else if (EndsWithCarriageReturn(removed) != EndsWithCarriageReturn(added))
        {
            tally.CarriageReturnDifferences++;
        }

        return true;
    }

    private static string StripCarriageReturn(string text)
    {
        return EndsWithCarriageReturn(text) ? text[..^1] : text;
    }

    private static bool EndsWithCarriageReturn(string text)
    {
        return text.Length > 0 && text[^1] == CarriageReturn;
    }

    private static bool HasMark(string text)
    {
        return text.Length > 0 && text[0] == ByteOrderMark;
    }

    private static string StripMark(string text)
    {
        return HasMark(text) ? text[1..] : text;
    }

    private struct Tally
    {
        public int CarriageReturnDifferences;
        public int MarkDifferences;
    }
}
