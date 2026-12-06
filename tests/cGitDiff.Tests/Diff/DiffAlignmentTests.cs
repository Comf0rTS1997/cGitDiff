using cGitDiff.Core.Diff;

namespace cGitDiff.Tests.Diff;

public sealed class DiffAlignmentTests
{
    private static DiffHunk Hunk(params DiffLine[] lines)
    {
        return new DiffHunk(1, 1, 1, 1, string.Empty, lines);
    }

    private static DiffLine Context(int old, int @new, string text)
    {
        return new DiffLine(DiffLineKind.Context, old, @new, text);
    }

    private static DiffLine Removed(int old, string text)
    {
        return new DiffLine(DiffLineKind.Removed, old, 0, text);
    }

    private static DiffLine Added(int @new, string text)
    {
        return new DiffLine(DiffLineKind.Added, 0, @new, text);
    }

    private static DiffLine NoNewline()
    {
        return new DiffLine(DiffLineKind.NoNewline, 0, 0, "\\ No newline at end of file");
    }

    [Fact]
    public void Context_lines_are_one_row_on_both_sides()
    {
        DiffSplitRow[] rows = DiffAlignment.Align(Hunk(Context(1, 1, "a"), Context(2, 2, "b")));

        Assert.Equal([new DiffSplitRow(DiffSplitRowKind.Context, 0, 0), new DiffSplitRow(DiffSplitRowKind.Context, 1, 1)], rows);
    }

    [Fact]
    public void A_removed_and_an_added_line_pair_up_as_a_changed_row()
    {
        DiffSplitRow[] rows = DiffAlignment.Align(Hunk(Context(1, 1, "a"), Removed(2, "b"), Added(2, "B"), Context(3, 3, "c")));

        Assert.Equal(
            [
                new DiffSplitRow(DiffSplitRowKind.Context, 0, 0),
                new DiffSplitRow(DiffSplitRowKind.Changed, 1, 2),
                new DiffSplitRow(DiffSplitRowKind.Context, 3, 3),
            ],
            rows);
    }

    [Fact]
    public void More_removed_than_added_lines_leave_fillers_on_the_right()
    {
        DiffSplitRow[] rows = DiffAlignment.Align(Hunk(Removed(1, "a"), Removed(2, "b"), Removed(3, "c"), Added(1, "A")));

        Assert.Equal(
            [
                new DiffSplitRow(DiffSplitRowKind.Changed, 0, 3),
                new DiffSplitRow(DiffSplitRowKind.Removed, 1, -1),
                new DiffSplitRow(DiffSplitRowKind.Removed, 2, -1),
            ],
            rows);
    }

    [Fact]
    public void More_added_than_removed_lines_leave_fillers_on_the_left()
    {
        DiffSplitRow[] rows = DiffAlignment.Align(Hunk(Removed(1, "a"), Added(1, "A"), Added(2, "B"), Added(3, "C")));

        Assert.Equal(
            [
                new DiffSplitRow(DiffSplitRowKind.Changed, 0, 1),
                new DiffSplitRow(DiffSplitRowKind.Added, -1, 2),
                new DiffSplitRow(DiffSplitRowKind.Added, -1, 3),
            ],
            rows);
    }

    [Fact]
    public void A_marker_after_a_context_line_is_a_row_on_both_sides()
    {
        DiffSplitRow[] rows = DiffAlignment.Align(Hunk(Context(1, 1, "a"), NoNewline()));

        Assert.Equal(new DiffSplitRow(DiffSplitRowKind.Marker, 1, 1), rows[1]);
    }

    [Fact]
    public void A_marker_inside_a_change_run_stays_on_the_side_of_its_line()
    {
        DiffSplitRow[] rows = DiffAlignment.Align(Hunk(Removed(1, "b"), NoNewline(), Added(1, "b"), Added(2, "c"), NoNewline()));

        Assert.Equal(
            [
                new DiffSplitRow(DiffSplitRowKind.Changed, 0, 2),
                new DiffSplitRow(DiffSplitRowKind.Added, -1, 3),
                new DiffSplitRow(DiffSplitRowKind.Marker, 1, -1),
                new DiffSplitRow(DiffSplitRowKind.Marker, -1, 4),
            ],
            rows);
    }

    [Fact]
    public void Every_line_of_a_hunk_is_in_exactly_one_row()
    {
        var lines = new List<DiffLine>();

        for (int i = 1; i <= 50; i++)
        {
            lines.Add(i % 5 == 0 ? Removed(i, $"r{i}") : Context(i, i, $"c{i}"));

            if (i % 10 == 0)
            {
                lines.Add(Added(i, $"a{i}"));
                lines.Add(Added(i + 1, $"b{i}"));
            }
        }

        DiffSplitRow[] rows = DiffAlignment.Align(Hunk([.. lines]));

        int[] seen = rows.SelectMany(r => new[] { r.LeftIndex, r.RightIndex }).Where(i => i >= 0).Distinct().Order().ToArray();
        Assert.Equal(Enumerable.Range(0, lines.Count).ToArray(), seen);
    }
}
