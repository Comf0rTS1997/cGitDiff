using cGitDiff.Core.Diff;

namespace cGitDiff.Diff;

public sealed partial class DiffDocumentBuilder
{
    private void AddInlineLines(DiffHunk hunk, int hunkIndex)
    {
        var removedRows = new List<int>();
        var addedRows = new List<int>();

        for (int i = 0; i < hunk.Lines.Length; i++)
        {
            DiffLine line = hunk.Lines[i];

            if (line.Kind == DiffLineKind.Context)
            {
                PairRun(removedRows, addedRows);
            }

            int row = rows.Count;

            if (line.Kind == DiffLineKind.Removed)
            {
                removedRows.Add(row);
            }
            else if (line.Kind == DiffLineKind.Added)
            {
                addedRows.Add(row);
            }

            rows.Add(ToRow(line, hunkIndex, i, DiffRow.None));
            texts.Add(ToText(line));
        }

        PairRun(removedRows, addedRows);
    }

    private void PairRun(List<int> removedRows, List<int> addedRows)
    {
        int paired = Math.Min(removedRows.Count, addedRows.Count);

        for (int i = 0; i < paired; i++)
        {
            rows[removedRows[i]] = rows[removedRows[i]] with { PairRow = addedRows[i] };
            rows[addedRows[i]] = rows[addedRows[i]] with { PairRow = removedRows[i] };
        }

        removedRows.Clear();
        addedRows.Clear();
    }

    private void AddSplitLines(DiffHunk hunk, int hunkIndex)
    {
        foreach (DiffSplitRow split in DiffAlignment.Align(hunk))
        {
            int rowIndex = rows.Count;
            int pair = split.Kind == DiffSplitRowKind.Changed ? rowIndex : DiffRow.None;
            AddSide(rows, texts, hunk, hunkIndex, split.LeftIndex, pair);
            AddSide(rightRows, rightTexts, hunk, hunkIndex, split.RightIndex, pair);
        }
    }

    private static void AddSide(List<DiffRow> target, List<string> targetTexts, DiffHunk hunk, int hunkIndex, int lineIndex, int pair)
    {
        if (lineIndex < 0)
        {
            target.Add(DiffRow.Special(DiffRowKind.Filler, hunkIndex));
            targetTexts.Add(string.Empty);
            return;
        }

        DiffLine line = hunk.Lines[lineIndex];
        target.Add(ToRow(line, hunkIndex, lineIndex, pair));
        targetTexts.Add(ToText(line));
    }

    private static DiffRow ToRow(DiffLine line, int hunkIndex, int lineIndex, int pair)
    {
        DiffRowKind kind = line.Kind == DiffLineKind.NoNewline ? DiffRowKind.Marker : DiffRowKind.Code;
        DiffRowChange change = line.Kind switch
        {
            DiffLineKind.Added => DiffRowChange.Added,
            DiffLineKind.Removed => DiffRowChange.Removed,
            _ => DiffRowChange.None,
        };

        return new DiffRow(kind, change, hunkIndex, lineIndex, line.OldLineNumber, line.NewLineNumber, pair);
    }

    private static string ToText(DiffLine line)
    {
        return line.Kind == DiffLineKind.NoNewline ? NoNewlineText : DiffRowText.Safe(line.DisplayText);
    }
}
