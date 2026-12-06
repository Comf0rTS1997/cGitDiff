using cGitDiff.Core.Diff;

namespace cGitDiff.Diff;

/// <summary>Lays a file diff out as the rows of one or two panes: collapsed regions, hunk headers and the lines of each hunk.</summary>
public sealed partial class DiffDocumentBuilder
{
    private const string NoNewlineText = "\\ No newline at end of file";

    private readonly DiffDocumentInputs inputs;
    private readonly bool isSplit;
    private readonly List<DiffRow> rows = [];
    private readonly List<string> texts = [];
    private readonly List<DiffRow> rightRows = [];
    private readonly List<string> rightTexts = [];
    private readonly Dictionary<int, object> items = [];

    private DiffDocumentBuilder(DiffDocumentInputs inputs)
    {
        this.inputs = inputs;
        isSplit = inputs.Mode == DiffViewMode.Split;
    }

    public static DiffDocumentModel Build(DiffDocumentInputs inputs)
    {
        return new DiffDocumentBuilder(inputs).Build();
    }

    private DiffDocumentModel Build()
    {
        DiffHunk[] hunks = inputs.File.Hunks;
        DiffGap[] gaps = DiffGapGeometry.Compute(hunks, inputs.TotalNewLines);

        for (int i = 0; i < hunks.Length; i++)
        {
            AddGap(gaps[i], false);
            AddHunk(hunks[i], i);
        }

        if (gaps.Length > 0)
        {
            AddGap(gaps[^1], true);
        }

        var primary = new DiffPaneModel(texts.ToArray(), rows.ToArray());
        DiffPaneModel? secondary = isSplit ? new DiffPaneModel(rightTexts.ToArray(), rightRows.ToArray()) : null;

        if (secondary is not null)
        {
            primary.PairPane = secondary;
            secondary.PairPane = primary;
        }

        return new DiffDocumentModel(inputs.Mode, primary, secondary, items, DiffRulerMarks.Compute(primary, secondary), gaps);
    }

    private void AddHunk(DiffHunk hunk, int hunkIndex)
    {
        int row = rows.Count;
        AddSpecial(DiffRowKind.HunkHeader, hunkIndex);
        items[row] = MakeHunkItem(hunk, hunkIndex);

        if (isSplit)
        {
            AddSplitLines(hunk, hunkIndex);
        }
        else
        {
            AddInlineLines(hunk, hunkIndex);
        }
    }

    private DiffHunkRowItem MakeHunkItem(DiffHunk hunk, int hunkIndex)
    {
        DiffRowActions actions = inputs.Actions;
        string range = $"@@ -{hunk.OldStart},{hunk.OldCount} +{hunk.NewStart},{hunk.NewCount} @@";
        return new DiffHunkRowItem(hunkIndex, range, hunk.HeaderText, actions.ShowStage, actions.ShowUnstage, actions.ShowDiscard, actions.Stage, actions.Unstage, actions.Discard);
    }

    private void AddSpecial(DiffRowKind kind, int hunkIndex)
    {
        rows.Add(DiffRow.Special(kind, hunkIndex));
        texts.Add(string.Empty);

        if (isSplit)
        {
            rightRows.Add(DiffRow.Special(kind, hunkIndex));
            rightTexts.Add(string.Empty);
        }
    }

    private void AddGap(DiffGap gap, bool isTrailing)
    {
        if (!gap.IsKnown || gap.Count <= 0)
        {
            return;
        }

        DiffGapReveal reveal = inputs.NewSideLines is null ? default : inputs.Expansion.Get(gap.Index);
        int head = Math.Min(reveal.Head, gap.Count);
        int tail = Math.Min(reveal.Tail, gap.Count - head);
        AddRevealed(gap, 0, head);

        if (head + tail < gap.Count)
        {
            AddGapRow(gap, gap.Count - head - tail, isTrailing);
        }

        AddRevealed(gap, gap.Count - tail, tail);
    }

    private void AddGapRow(DiffGap gap, int hiddenCount, bool isTrailing)
    {
        int row = rows.Count;
        AddSpecial(DiffRowKind.Gap, gap.Index);
        bool isLeading = gap.Index == 0;
        string caption = hiddenCount == 1 ? "1 unchanged line" : $"{hiddenCount} unchanged lines";
        var up = new DiffExpandRequest(gap.Index, DiffExpandDirection.Up);
        var down = new DiffExpandRequest(gap.Index, DiffExpandDirection.Down);
        var all = new DiffExpandRequest(gap.Index, DiffExpandDirection.All);
        items[row] = new DiffGapRowItem(gap.Index, caption, inputs.CanExpand, !isTrailing, !isLeading, up, down, all, inputs.Actions.Expand);
    }

    private void AddRevealed(DiffGap gap, int offset, int count)
    {
        string[]? lines = inputs.NewSideLines;

        if (lines is null)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            int newNumber = gap.NewFirst + offset + i;
            int oldNumber = gap.OldFirst + offset + i;

            if (newNumber < 1 || newNumber > lines.Length)
            {
                return;
            }

            var row = new DiffRow(DiffRowKind.Code, DiffRowChange.None, gap.Index, DiffRow.None, oldNumber, newNumber, DiffRow.None);
            AddBoth(row, row, lines[newNumber - 1]);
        }
    }

    private void AddBoth(DiffRow leftRow, DiffRow rightRow, string text)
    {
        rows.Add(leftRow);
        texts.Add(text);

        if (isSplit)
        {
            rightRows.Add(rightRow);
            rightTexts.Add(text);
        }
    }
}
