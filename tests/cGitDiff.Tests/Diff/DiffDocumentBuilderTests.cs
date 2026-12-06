using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;

namespace cGitDiff.Tests.Diff;

public sealed class DiffDocumentBuilderTests
{
    private static readonly ICommand NoCommand = new RelayCommand(() =>
    {
    });
    private static readonly DiffRowActions NoActions = new(false, false, false, NoCommand, NoCommand, NoCommand, NoCommand);

    private static DiffDocumentModel Build(DiffViewMode mode, DiffExpansion expansion, string[]? newSide, bool canExpand)
    {
        return DiffDocumentBuilder.Build(new DiffDocumentInputs(DiffSamples.TwoHunks(), mode, expansion, newSide, newSide?.Length, canExpand, NoActions));
    }

    private static string[] NewSideLines()
    {
        return DiffContentLines.Split(DiffSamples.NewSideContent());
    }

    [Fact]
    public void Inline_rows_are_a_header_then_each_line_of_the_hunk_and_a_collapsed_row_between_hunks()
    {
        DiffDocumentModel model = Build(DiffViewMode.Inline, DiffExpansion.Empty, null, false);

        DiffRowKind[] kinds = model.Primary.Rows.Select(r => r.Kind).ToArray();
        Assert.Equal(
            [
                DiffRowKind.HunkHeader, DiffRowKind.Code, DiffRowKind.Code, DiffRowKind.Code, DiffRowKind.Code,
                DiffRowKind.Gap,
                DiffRowKind.HunkHeader, DiffRowKind.Code, DiffRowKind.Code, DiffRowKind.Code, DiffRowKind.Code,
            ],
            kinds);
        Assert.Null(model.Secondary);
        Assert.Equal(["", "line 1", "line 2", "LINE 2", "line 3", "", "", "line 39", "line 40", "LINE 40", "line 41"], model.Primary.Texts);
    }

    [Fact]
    public void The_document_text_has_one_line_per_row()
    {
        DiffDocumentModel model = Build(DiffViewMode.Inline, DiffExpansion.Empty, null, false);

        Assert.Equal(model.RowCount, model.Primary.Text.Split('\n').Length);
    }

    [Fact]
    public void Inline_pairs_a_removed_line_with_the_added_line_that_replaces_it()
    {
        DiffDocumentModel model = Build(DiffViewMode.Inline, DiffExpansion.Empty, null, false);

        DiffRow removed = model.Primary.Rows[2];
        DiffRow added = model.Primary.Rows[3];

        Assert.Equal((DiffRowChange.Removed, 3), (removed.Change, removed.PairRow));
        Assert.Equal((DiffRowChange.Added, 2), (added.Change, added.PairRow));
        Assert.Equal((2, 0), (removed.OldLineNumber, removed.NewLineNumber));
        Assert.Equal((0, 2), (added.OldLineNumber, added.NewLineNumber));
    }

    [Fact]
    public void Split_has_two_panes_of_the_same_length_with_the_pair_on_one_row()
    {
        DiffDocumentModel model = Build(DiffViewMode.Split, DiffExpansion.Empty, null, false);

        Assert.True(model.IsSplit);
        Assert.Equal(model.Primary.Rows.Length, model.Secondary!.Rows.Length);
        Assert.Equal("line 2", model.Primary.Texts[2]);
        Assert.Equal("LINE 2", model.Secondary.Texts[2]);
        Assert.Equal(2, model.Primary.Rows[2].PairRow);
        Assert.Same(model.Secondary, model.Primary.PairPane);
    }

    [Fact]
    public void A_split_row_with_only_one_side_has_a_filler_on_the_other()
    {
        string text = DiffTestKit.Join("diff --git a/g.txt b/g.txt", "index 1..2 100644", "--- a/g.txt", "+++ b/g.txt", "@@ -1,2 +1,3 @@", " a", "+b", " c");
        DiffFile file = DiffGitParser.Parse(System.Text.Encoding.UTF8.GetBytes(text)).Single();

        DiffDocumentModel model = DiffDocumentBuilder.Build(new DiffDocumentInputs(file, DiffViewMode.Split, DiffExpansion.Empty, null, null, false, NoActions));

        Assert.Equal(DiffRowKind.Filler, model.Primary.Rows[2].Kind);
        Assert.Equal(DiffRowChange.Added, model.Secondary!.Rows[2].Change);
    }

    [Fact]
    public void The_collapsed_row_counts_the_hidden_lines_between_the_hunks()
    {
        DiffDocumentModel model = Build(DiffViewMode.Inline, DiffExpansion.Empty, null, true);

        var gap = Assert.IsType<DiffGapRowItem>(model.RowItems[5]);

        Assert.Equal("35 unchanged lines", gap.Caption);
        Assert.True(gap.CanExpand);
        Assert.True(gap.ShowUp && gap.ShowDown);
    }

    [Fact]
    public void Without_a_content_source_the_collapsed_row_cannot_expand()
    {
        DiffDocumentModel model = Build(DiffViewMode.Inline, DiffExpansion.Empty, null, false);

        Assert.False(Assert.IsType<DiffGapRowItem>(model.RowItems[5]).CanExpand);
    }

    [Fact]
    public void The_lines_after_the_last_hunk_get_a_collapsed_row_once_the_file_length_is_known()
    {
        DiffDocumentModel known = Build(DiffViewMode.Inline, DiffExpansion.Empty, NewSideLines(), true);

        var trailing = known.RowItems.Values.OfType<DiffGapRowItem>().Last();

        Assert.Equal("9 unchanged lines", trailing.Caption);
        Assert.False(trailing.ShowUp);
        Assert.Equal(2, known.Gaps.Count(g => g.IsKnown && g.Count > 0));
    }

    [Fact]
    public void Expanding_down_reveals_lines_below_the_hunk_above_with_both_numbers()
    {
        DiffExpansion expansion = DiffExpansion.Empty.Expand(1, DiffExpandDirection.Down, 35);

        DiffDocumentModel model = Build(DiffViewMode.Inline, expansion, NewSideLines(), true);

        DiffRow first = model.Primary.Rows[5];
        Assert.Equal((DiffRowKind.Code, 4, 4), (first.Kind, first.OldLineNumber, first.NewLineNumber));
        Assert.Equal("line 4", model.Primary.Texts[5]);
        Assert.Equal("15 unchanged lines", Assert.IsType<DiffGapRowItem>(model.RowItems[25]).Caption);
    }

    [Fact]
    public void Expanding_up_reveals_the_lines_right_above_the_next_hunk()
    {
        DiffExpansion expansion = DiffExpansion.Empty.Expand(1, DiffExpandDirection.Up, 35);

        DiffDocumentModel model = Build(DiffViewMode.Inline, expansion, NewSideLines(), true);

        int header = Array.FindIndex(model.Primary.Rows, 6, r => r.Kind == DiffRowKind.HunkHeader);
        Assert.Equal("line 38", model.Primary.Texts[header - 1]);
        Assert.Equal(38, model.Primary.Rows[header - 1].NewLineNumber);
    }

    [Fact]
    public void Expanding_all_removes_the_collapsed_row_and_keeps_the_numbers_continuous()
    {
        DiffExpansion expansion = DiffExpansion.Empty.Expand(1, DiffExpandDirection.All, 35);

        DiffDocumentModel model = Build(DiffViewMode.Inline, expansion, NewSideLines(), true);

        Assert.DoesNotContain(model.Primary.Rows.Where((_, i) => model.RowItems.TryGetValue(i, out object? item) && item is DiffGapRowItem { GapIndex: 1 }), r => true);
        int[] numbers = model.Primary.Rows.Where(r => r.Kind == DiffRowKind.Code && r.NewLineNumber > 0).Select(r => r.NewLineNumber).ToArray();
        Assert.Equal(numbers.Order().ToArray(), numbers);
        Assert.Contains(20, numbers);
    }

    [Fact]
    public void An_expansion_never_reveals_more_than_the_region_holds()
    {
        DiffExpansion expansion = DiffExpansion.Empty.Expand(1, DiffExpandDirection.Down, 35).Expand(1, DiffExpandDirection.Down, 35).Expand(1, DiffExpandDirection.Up, 35);

        DiffGapReveal reveal = expansion.Get(1);

        Assert.True(reveal.Head + reveal.Tail <= 35);
        Assert.Equal(35, reveal.Head + reveal.Tail);
    }

    [Fact]
    public void Ruler_marks_cover_each_run_of_changes_and_say_what_kind()
    {
        DiffDocumentModel model = Build(DiffViewMode.Inline, DiffExpansion.Empty, null, false);

        Assert.Equal(
            [new DiffRulerMark(2, 2, DiffRulerKind.Modified), new DiffRulerMark(8, 2, DiffRulerKind.Modified)],
            model.Marks);
    }

    [Fact]
    public void Split_ruler_marks_count_a_changed_pair_as_one_row()
    {
        DiffDocumentModel model = Build(DiffViewMode.Split, DiffExpansion.Empty, null, false);

        Assert.Equal(new DiffRulerMark(2, 1, DiffRulerKind.Modified), model.Marks[0]);
    }

    [Fact]
    public void Hunk_row_items_show_the_range_and_the_function_context()
    {
        string text = DiffTestKit.Join("diff --git a/g.cs b/g.cs", "index 1..2 100644", "--- a/g.cs", "+++ b/g.cs", "@@ -4,2 +4,2 @@ void Run()", "-a", "+b", " c");
        DiffFile file = DiffGitParser.Parse(System.Text.Encoding.UTF8.GetBytes(text)).Single();

        DiffDocumentModel model = DiffDocumentBuilder.Build(new DiffDocumentInputs(file, DiffViewMode.Inline, DiffExpansion.Empty, null, null, false, NoActions));

        var item = Assert.IsType<DiffHunkRowItem>(model.RowItems[1]);

        Assert.Equal("3 unchanged lines", Assert.IsType<DiffGapRowItem>(model.RowItems[0]).Caption);
        Assert.Equal(("@@ -4,2 +4,2 @@", "void Run()"), (item.RangeText, item.ContextText));
    }

    [Fact]
    public void A_no_newline_marker_is_its_own_row_with_the_marker_text()
    {
        string text = DiffTestKit.Join("diff --git a/g.txt b/g.txt", "index 1..2 100644", "--- a/g.txt", "+++ b/g.txt", "@@ -1 +1,2 @@", "-a", "\\ No newline at end of file", "+a", "+b");
        DiffFile file = DiffGitParser.Parse(System.Text.Encoding.UTF8.GetBytes(text)).Single();

        DiffDocumentModel model = DiffDocumentBuilder.Build(new DiffDocumentInputs(file, DiffViewMode.Inline, DiffExpansion.Empty, null, null, false, NoActions));

        Assert.Equal(DiffRowKind.Marker, model.Primary.Rows[2].Kind);
        Assert.Equal("\\ No newline at end of file", model.Primary.Texts[2]);
        Assert.Equal(3, model.Primary.Rows[1].PairRow);
    }

    [Fact]
    public void The_gap_geometry_matches_the_hunk_numbers_for_a_hunk_that_only_adds()
    {
        var hunks = new[] { new DiffHunk(0, 0, 1, 2, string.Empty, [new DiffLine(DiffLineKind.Added, 0, 1, "a"), new DiffLine(DiffLineKind.Added, 0, 2, "b")]) };

        DiffGap[] gaps = DiffGapGeometry.Compute(hunks, 2);

        Assert.Equal(0, gaps[0].Count);
        Assert.Equal(0, gaps[1].Count);
    }

    [Fact]
    public void Content_lines_drop_the_final_newline_and_carriage_returns()
    {
        string[] lines = DiffContentLines.Split(System.Text.Encoding.UTF8.GetBytes("a\r\nb\n"));

        Assert.Equal(["a", "b"], lines);
        Assert.Empty(DiffContentLines.Split([]));
        Assert.Equal(["x"], DiffContentLines.Split(System.Text.Encoding.UTF8.GetBytes("x")));
    }

    [Fact]
    public void Sizes_read_like_file_sizes()
    {
        Assert.Equal("0 B", DiffSizeText.Format(0));
        Assert.Equal("1.5 KB", DiffSizeText.Format(1536));
        Assert.Equal("2 MB", DiffSizeText.Format(2 * 1024 * 1024));
        Assert.Equal("unknown", DiffSizeText.Format(null));
    }
}
