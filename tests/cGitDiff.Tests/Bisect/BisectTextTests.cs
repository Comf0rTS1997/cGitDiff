using cGitDiff.Bisect;
using cGitDiff.Core.Bisect;
using cGitDiff.RichText;
using cGitDiff.Shell;
using static cGitDiff.Tests.Bisect.BisectTestStates;

namespace cGitDiff.Tests.Bisect;

public sealed class BisectTextTests
{
    [Fact]
    public void The_bar_while_testing_names_the_commit_and_the_steps_left()
    {
        Assert.Equal(
            "Bisect mode — testing 3000000 under test. Build and try it, then mark it. About 1 more step.",
            BisectText.StateBarTesting(Testing()).ToPlain());
    }

    [Fact]
    public void The_testing_bar_bolds_the_lead_in_and_sets_the_id_in_the_code_font()
    {
        RichTextLine text = BisectText.StateBarTesting(Testing());

        Assert.Equal(("Bisect mode", RichTextRunStyle.Bold), (text.Runs[0].Text, text.Runs[0].Style));
        Assert.Equal(("3000000", RichTextRunStyle.Mono), (text.Runs[2].Text, text.Runs[2].Style));
        Assert.All(text.Runs.Skip(3), run => Assert.Equal(RichTextRunStyle.Plain, run.Style));
    }

    [Fact]
    public void A_commit_message_with_markdown_or_private_characters_is_only_ever_plain_text()
    {
        string message = "**sneaky** `ticks` " + (char)0xE000 + (char)0xE001;
        var state = Testing() with
        {
            Headers = new Dictionary<GitObjectId, cGitDiff.Core.History.HistoryCommitHeader> { [Test] = Header(Test, message, "Cy", BadTime) },
        };

        RichTextLine text = BisectText.StateBarTesting(state);

        Assert.Equal(2, text.Runs.Count(run => run.Style != RichTextRunStyle.Plain));
        Assert.Contains(message, text.ToPlain(), StringComparison.Ordinal);
        Assert.Contains(text.Runs, run => run.Style == RichTextRunStyle.Plain && run.Text.Contains(message, StringComparison.Ordinal));
    }

    [Fact]
    public void The_start_intro_bolds_the_two_verdict_words()
    {
        RichTextLine intro = BisectText.StartIntro();

        Assert.Equal(["good", "bad"], intro.Runs.Where(run => run.IsBold).Select(run => run.Text));
        Assert.StartsWith("cGitDiff checks out the commits between these two", intro.ToPlain(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_skipped_only_bar_sets_every_possible_commit_in_the_code_font()
    {
        RichTextLine text = BisectText.StateBarSkippedOnly(SkippedOnly());

        Assert.Equal(["2000000", "5000000"], text.Runs.Where(run => run.IsMono).Select(run => run.Text));
        Assert.Equal("Only skipped commits are left", text.Runs[0].Text);
        Assert.True(text.Runs[0].IsBold);
    }

    [Theory]
    [InlineData(0, "The next mark settles it.")]
    [InlineData(1, "About 1 more step.")]
    [InlineData(4, "About 4 more steps.")]
    public void The_steps_sentence_follows_the_count(int steps, string sentence)
    {
        Assert.EndsWith(sentence, BisectText.StateBarTesting(Testing() with { StepsLeft = steps }).ToPlain());
    }

    [Fact]
    public void The_found_bar_gives_the_commit_message_author_and_age()
    {
        RichTextLine text = BisectText.StateBarFirstBad(Found(), BadTime.AddHours(3));

        Assert.Equal("5000000 is the first bad commit — the bad one · Ada, 3 hours ago", text.ToPlain());
        Assert.Equal("5000000 is the first bad commit", string.Concat(text.Runs.TakeWhile(run => run.IsBold).Select(run => run.Text)));
        Assert.True(text.Runs[0].IsMono);
    }

    [Fact]
    public void The_found_bar_still_names_the_commit_when_its_message_is_unknown()
    {
        RichTextLine text = BisectText.StateBarFirstBad(Found() with { Headers = new Dictionary<GitObjectId, cGitDiff.Core.History.HistoryCommitHeader>() }, BadTime);

        Assert.Equal("5000000 is the first bad commit", text.ToPlain());
    }

    [Fact]
    public void The_skipped_only_bar_lists_the_possible_commits()
    {
        Assert.Equal(
            "Only skipped commits are left — the first bad commit is one of 2000000, 5000000.",
            BisectText.StateBarSkippedOnly(SkippedOnly()).ToPlain());
    }

    [Fact]
    public void The_toasts_say_what_just_happened()
    {
        Assert.Equal("Marked good — now testing 3000000", BisectText.Marked(BisectVerdict.Good, Test));
        Assert.Equal("Marked skipped — now testing 3000000", BisectText.Marked(BisectVerdict.Skip, Test));
        Assert.Equal("Found it: 5000000 is the first bad commit", BisectText.Found(Bad));
        Assert.Equal("Bisect ended — back on main", BisectText.Ended("main"));
        Assert.Equal("Bisect ended — back on the commit you started from", BisectText.Ended(null));
    }

    [Theory]
    [InlineData(9, 3, "9 commits in between · about 3 steps.")]
    [InlineData(1, 0, "1 commit in between · about 1 step.")]
    public void The_start_dialog_summary_counts_the_commits_and_the_steps(int inBetween, int steps, string expected)
    {
        var plan = new BisectPlan(Header(Good, "the good one", "Bo", BadTime), Header(Bad, "the bad one", "Ada", BadTime), inBetween, steps);

        Assert.StartsWith(expected, BisectText.StartSummary(plan));
        Assert.EndsWith("The older commit is the good one. Uncommitted changes are stashed and come back when the bisect ends. Until you finish or end the bisect, only History works.", BisectText.StartSummary(plan));
    }

    [Fact]
    public void The_start_dialog_shows_both_commits_with_their_roles()
    {
        var plan = new BisectPlan(Header(Good, "the good one", "Bo", BadTime), Header(Bad, "the bad one", "Ada", BadTime), 4, 2);

        var dialog = new BisectStartDialogViewModel(plan);

        Assert.Equal(new BisectStartRow(BisectChipKind.Good, "start · good", "1000000", "the good one"), dialog.Good);
        Assert.Equal(new BisectStartRow(BisectChipKind.Bad, "end · bad", "5000000", "the bad one"), dialog.Bad);
        Assert.StartsWith("4 commits in between · about 2 steps.", dialog.Summary);
    }
}
