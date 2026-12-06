using cGitDiff.Core.Diff;

namespace cGitDiff.Tests.Diff;

public sealed class DiffWordDiffTests
{
    private static string[] Marked(string text, DiffWordSpan[] spans)
    {
        return spans.Select(s => text.Substring(s.Start, s.Length)).ToArray();
    }

    [Fact]
    public void A_changed_word_is_the_only_span_on_each_side()
    {
        DiffWordResult result = DiffWordDiff.Compute("var count = items.Length;", "var total = items.Length;");

        Assert.False(result.IsWholeLine);
        Assert.Equal(["count"], Marked("var count = items.Length;", result.OldSpans));
        Assert.Equal(["total"], Marked("var total = items.Length;", result.NewSpans));
    }

    [Fact]
    public void An_inserted_argument_is_marked_only_on_the_new_side()
    {
        DiffWordResult result = DiffWordDiff.Compute("Run(first)", "Run(first, second)");

        Assert.Empty(result.OldSpans);
        Assert.Equal([", second"], Marked("Run(first, second)", result.NewSpans));
    }

    [Fact]
    public void Two_changes_with_only_whitespace_between_them_become_one_span()
    {
        DiffWordResult result = DiffWordDiff.Compute("alpha beta gamma delta", "alpha ONE TWO delta");

        Assert.Equal(["ONE TWO"], Marked("alpha ONE TWO delta", result.NewSpans));
        Assert.Equal(["beta gamma"], Marked("alpha beta gamma delta", result.OldSpans));
    }

    [Fact]
    public void Two_changes_with_a_shared_word_between_them_stay_separate()
    {
        DiffWordResult result = DiffWordDiff.Compute("one two three four five", "ONE two three FOUR five");

        Assert.Equal(["ONE", "FOUR"], Marked("ONE two three FOUR five", result.NewSpans));
    }

    [Fact]
    public void Lines_with_almost_nothing_in_common_get_a_whole_line_tint()
    {
        DiffWordResult result = DiffWordDiff.Compute("completely different text here", "xyz 123");

        Assert.True(result.IsWholeLine);
        Assert.Empty(result.OldSpans);
    }

    [Fact]
    public void A_line_longer_than_the_cap_gets_a_whole_line_tint()
    {
        string longLine = new('a', DiffWordDiff.MaxLineLength + 1);

        Assert.True(DiffWordDiff.Compute(longLine, longLine + "b").IsWholeLine);
        Assert.True(DiffWordDiff.Compute("short", longLine).IsWholeLine);
    }

    [Fact]
    public void A_line_at_the_cap_is_still_diffed()
    {
        string line = new string('a', DiffWordDiff.MaxLineLength - 8) + " old ";
        string other = new string('a', DiffWordDiff.MaxLineLength - 8) + " new ";

        Assert.False(DiffWordDiff.Compute(line, other).IsWholeLine);
    }

    [Fact]
    public void Identical_lines_have_no_spans()
    {
        DiffWordResult result = DiffWordDiff.Compute("same text", "same text");

        Assert.Empty(result.OldSpans);
        Assert.Empty(result.NewSpans);
        Assert.False(result.IsWholeLine);
    }

    [Fact]
    public void Spans_never_run_past_the_text()
    {
        const string Old = "foo(bar, baz) { return 1; }";
        const string New = "foo(bar) { return 2; }";

        DiffWordResult result = DiffWordDiff.Compute(Old, New);

        Assert.All(result.OldSpans, s => Assert.InRange(s.Start + s.Length, 1, Old.Length));
        Assert.All(result.NewSpans, s => Assert.InRange(s.Start + s.Length, 1, New.Length));
    }

    [Fact]
    public void The_cache_returns_the_same_result_for_a_pair_and_stays_bounded()
    {
        var cache = new DiffWordDiffCache();

        DiffWordResult first = cache.Get("a b c", "a x c");
        DiffWordResult second = cache.Get("a b c", "a x c");

        Assert.Same(first, second);
        Assert.Equal(1, cache.Count);

        for (int i = 0; i < 5000; i++)
        {
            cache.Get($"line {i}", $"line {i + 1}");
        }

        Assert.InRange(cache.Count, 1, 2048);
    }
}
