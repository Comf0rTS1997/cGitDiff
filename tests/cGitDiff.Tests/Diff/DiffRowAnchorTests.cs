using cGitDiff.Diff;

namespace cGitDiff.Tests.Diff;

/// <summary>Tests for finding, in a rebuilt pane, the row that shows what a row of the old pane showed.</summary>
public sealed class DiffRowAnchorTests
{
    private const int LookBackRows = 20;
    private const int HugePaneRows = 200_000;
    private const int InHunk = 0;

    private static DiffRow Header(int hunk)
    {
        return DiffRow.Special(DiffRowKind.HunkHeader, hunk);
    }

    private static DiffRow Gap(int region)
    {
        return DiffRow.Special(DiffRowKind.Gap, region);
    }

    private static DiffRow Line(int oldNumber, int newNumber)
    {
        return new DiffRow(DiffRowKind.Code, DiffRowChange.None, InHunk, InHunk, oldNumber, newNumber, DiffRow.None);
    }

    private static DiffRow Removed(int oldNumber)
    {
        return new DiffRow(DiffRowKind.Code, DiffRowChange.Removed, InHunk, InHunk, oldNumber, 0, DiffRow.None);
    }

    private static DiffRow Revealed(int region, int number)
    {
        return new DiffRow(DiffRowKind.Code, DiffRowChange.None, region, DiffRow.None, number, number, DiffRow.None);
    }

    private static DiffPaneModel Pane(params DiffRow[] rows)
    {
        return new DiffPaneModel(rows.Select(_ => string.Empty).ToArray(), rows);
    }

    [Fact]
    public void A_code_row_is_found_by_its_new_line_number_wherever_it_moved_to()
    {
        DiffPaneModel previous = Pane(Header(0), Line(5, 5), Line(6, 6));
        DiffPaneModel next = Pane(Header(0), Line(1, 1), Line(2, 2), Line(6, 6));

        Assert.Equal(3, DiffRowAnchor.Find(previous, 2, next));
    }

    [Fact]
    public void A_removed_row_is_found_by_its_old_number_and_never_by_a_new_number_that_equals_it()
    {
        DiffPaneModel previous = Pane(Header(0), Removed(7));
        DiffPaneModel next = Pane(Header(0), Line(7, 7), Removed(7));

        Assert.Equal(2, DiffRowAnchor.Find(previous, 1, next));
    }

    [Fact]
    public void A_hunk_header_is_found_by_its_hunk()
    {
        DiffPaneModel previous = Pane(Header(0), Header(1));
        DiffPaneModel next = Pane(Gap(0), Header(0), Line(1, 1), Header(1));

        Assert.Equal(3, DiffRowAnchor.Find(previous, 1, next));
    }

    [Fact]
    public void A_collapsed_region_is_found_as_itself_or_as_its_first_revealed_line()
    {
        DiffPaneModel previous = Pane(Header(0), Gap(1));
        DiffPaneModel collapsed = Pane(Header(0), Line(1, 1), Gap(1));
        DiffPaneModel revealed = Pane(Header(0), Line(1, 1), Revealed(1, 10), Revealed(1, 11));

        Assert.Equal(2, DiffRowAnchor.Find(previous, 1, collapsed));
        Assert.Equal(2, DiffRowAnchor.Find(previous, 1, revealed));
    }

    [Fact]
    public void A_revealed_line_that_is_gone_falls_back_to_its_collapsed_region_but_an_exact_match_wins()
    {
        DiffPaneModel previous = Pane(Header(0), Revealed(1, 12));
        DiffPaneModel collapsed = Pane(Header(0), Gap(1));
        DiffPaneModel stillThere = Pane(Header(0), Gap(1), Line(12, 12));

        Assert.Equal(1, DiffRowAnchor.Find(previous, 1, collapsed));
        Assert.Equal(2, DiffRowAnchor.Find(previous, 1, stillThere));
    }

    [Fact]
    public void A_row_without_a_counterpart_takes_the_nearest_row_above_it_that_has_one()
    {
        DiffPaneModel previous = Pane(Header(0), Line(1, 1), Line(2, 2), Line(3, 3), Line(4, 4));
        DiffPaneModel next = Pane(Header(0), Line(2, 2));

        Assert.Equal(1, DiffRowAnchor.Find(previous, 4, next));
    }

    [Fact]
    public void Only_the_rows_just_above_are_tried_so_a_far_off_counterpart_is_not_one()
    {
        DiffRow[] rows = [Header(0), .. Enumerable.Range(1, LookBackRows + 5).Select(i => Line(i, i))];
        DiffPaneModel previous = Pane(rows);
        DiffPaneModel nearEnough = Pane(Line(rows.Length - LookBackRows + 1, rows.Length - LookBackRows + 1));
        DiffPaneModel tooFar = Pane(Line(1, 1));

        Assert.NotNull(DiffRowAnchor.Find(previous, rows.Length - 1, nearEnough));
        Assert.Null(DiffRowAnchor.Find(previous, rows.Length - 1, tooFar));
    }

    [Fact]
    public void A_row_just_past_the_end_of_the_old_pane_starts_from_its_last_row()
    {
        DiffPaneModel previous = Pane(Header(0), Line(1, 1));
        DiffPaneModel next = Pane(Line(1, 1));

        Assert.Equal(0, DiffRowAnchor.Find(previous, 5, next));
    }

    [Fact]
    public void Two_rows_that_both_match_resolve_to_the_first_of_them()
    {
        DiffPaneModel previous = Pane(Line(3, 3));
        DiffPaneModel next = Pane(Header(0), Line(3, 3), Line(3, 3));

        Assert.Equal(1, DiffRowAnchor.Find(previous, 0, next));
    }

    [Fact]
    public void A_pane_of_a_whole_long_file_gives_the_row_of_the_nearest_candidate_that_has_one()
    {
        DiffRow[] rows = Enumerable.Range(1, HugePaneRows).Select(i => Line(i, i)).ToArray();
        DiffPaneModel next = Pane(rows);
        DiffPaneModel previous = Pane(Line(HugePaneRows, HugePaneRows), Line(HugePaneRows + 1, HugePaneRows + 1));

        Assert.Equal(HugePaneRows - 1, DiffRowAnchor.Find(previous, 1, next));
    }
}
