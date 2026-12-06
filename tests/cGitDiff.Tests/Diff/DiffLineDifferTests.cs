using System.Text;
using cGitDiff.Core.Diff;

namespace cGitDiff.Tests.Diff;

public sealed class DiffLineDifferTests
{
    private static DiffHunk[] Diff(string oldText, string newText, int context, DiffWhitespaceMode whitespace)
    {
        return DiffLineDiffer.Diff(DiffTextLines.Split(Encoding.UTF8.GetBytes(oldText)), DiffTextLines.Split(Encoding.UTF8.GetBytes(newText)), new DiffOptions(context, whitespace));
    }

    private static string Render(DiffHunk hunk)
    {
        string body = string.Concat(hunk.Lines.Select(l => l.Kind switch
        {
            DiffLineKind.Added => "+" + l.Text + "|",
            DiffLineKind.Removed => "-" + l.Text + "|",
            DiffLineKind.NoNewline => "\\|",
            _ => " " + l.Text + "|",
        }));
        return $"@@ -{hunk.OldStart},{hunk.OldCount} +{hunk.NewStart},{hunk.NewCount} @@ {body}";
    }

    private static string Lines(int count, Func<int, string> line)
    {
        return string.Concat(Enumerable.Range(1, count).Select(i => line(i) + "\n"));
    }

    [Fact]
    public void Myers_marks_the_minimum_edit_script()
    {
        DiffEditScript script = DiffMyers.Compute([1, 2, 3, 4, 5], [1, 3, 4, 6, 5], 100);

        Assert.Equal([false, true, false, false, false], script.Deleted);
        Assert.Equal([false, false, false, true, false], script.Inserted);
    }

    [Fact]
    public void Myers_replaces_everything_when_the_distance_cap_is_exceeded()
    {
        int[] first = Enumerable.Range(0, 50).ToArray();
        int[] second = Enumerable.Range(100, 50).ToArray();

        DiffEditScript script = DiffMyers.Compute(first, second, 10);

        Assert.All(script.Deleted, flag => Assert.True(flag));
        Assert.All(script.Inserted, flag => Assert.True(flag));
    }

    [Fact]
    public void Myers_handles_empty_sides()
    {
        Assert.Equal([true, true], DiffMyers.Compute([1, 2], [], 10).Deleted);
        Assert.Equal([true], DiffMyers.Compute([], [7], 10).Inserted);
    }

    [Fact]
    public void A_changed_line_gets_context_around_it_like_git()
    {
        DiffHunk hunk = Assert.Single(Diff(Lines(10, i => $"l{i}"), Lines(10, i => i == 5 ? "L5" : $"l{i}"), 3, DiffWhitespaceMode.Show));

        Assert.Equal((2, 7, 2, 7), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount));
        Assert.Equal(["l2", "l3", "l4", "l5", "L5", "l6", "l7", "l8"], hunk.Lines.Select(l => l.Text));
    }

    [Fact]
    public void Two_distant_changes_make_two_hunks_and_near_ones_merge()
    {
        string oldText = Lines(40, i => $"l{i}");

        DiffHunk[] far = Diff(oldText, Lines(40, i => i is 5 or 35 ? "X" : $"l{i}"), 3, DiffWhitespaceMode.Show);
        DiffHunk[] near = Diff(oldText, Lines(40, i => i is 5 or 12 ? "X" : $"l{i}"), 3, DiffWhitespaceMode.Show);

        Assert.Equal(2, far.Length);
        Assert.Single(near);
    }

    [Fact]
    public void Full_file_context_gives_one_hunk_with_every_line()
    {
        DiffHunk hunk = Assert.Single(Diff(Lines(30, i => $"l{i}"), Lines(30, i => i == 15 ? "X" : $"l{i}"), DiffOptions.FullFileContext, DiffWhitespaceMode.Show));

        Assert.Equal((1, 30, 1, 30), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount));
        Assert.Equal(31, hunk.Lines.Length);
    }

    [Fact]
    public void A_new_file_is_one_hunk_of_added_lines_starting_at_zero()
    {
        DiffHunk hunk = Assert.Single(Diff(string.Empty, "a\nb\n", 3, DiffWhitespaceMode.Show));

        Assert.Equal((0, 0, 1, 2), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount));
        Assert.All(hunk.Lines, l => Assert.Equal(DiffLineKind.Added, l.Kind));
    }

    [Fact]
    public void Line_numbers_count_from_one_on_each_side()
    {
        DiffHunk hunk = Assert.Single(Diff("a\nb\nc\n", "a\nx\nb\nc\n", 3, DiffWhitespaceMode.Show));

        DiffLine added = Assert.Single(hunk.Lines, l => l.Kind == DiffLineKind.Added);
        Assert.Equal((0, 2), (added.OldLineNumber, added.NewLineNumber));
        Assert.Equal((2, 3), (hunk.Lines.Last(l => l.Text == "b").OldLineNumber, hunk.Lines.Last(l => l.Text == "b").NewLineNumber));
    }

    [Fact]
    public void A_missing_final_newline_makes_the_last_line_differ_and_adds_a_marker()
    {
        DiffHunk hunk = Assert.Single(Diff("a\nb", "a\nb\n", 3, DiffWhitespaceMode.Show));

        Assert.Equal([DiffLineKind.Context, DiffLineKind.Removed, DiffLineKind.NoNewline, DiffLineKind.Added], hunk.Lines.Select(l => l.Kind));
    }

    [Fact]
    public void Ignoring_whitespace_changes_hides_indentation_only_edits()
    {
        DiffHunk[] hunks = Diff("a\n  b\nc\n", "a\n b\nc\n", 3, DiffWhitespaceMode.IgnoreChanges);

        Assert.Empty(hunks);
        Assert.NotEmpty(Diff("a\n  b\nc\n", "a\n b\nc\n", 3, DiffWhitespaceMode.Show));
    }

    [Fact]
    public void Ignoring_all_whitespace_hides_inner_spacing_edits()
    {
        Assert.Empty(Diff("a b\n", "ab\n", 3, DiffWhitespaceMode.IgnoreAll));
        Assert.NotEmpty(Diff("a b\n", "ab\n", 3, DiffWhitespaceMode.IgnoreChanges));
    }

    [Fact]
    public void Equal_texts_have_no_hunks()
    {
        Assert.Empty(Diff("a\nb\n", "a\nb\n", 3, DiffWhitespaceMode.Show));
    }
}
