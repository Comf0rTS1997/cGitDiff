using cGitDiff.Bisect;
using cGitDiff.Core.Bisect;
using static cGitDiff.Tests.Bisect.BisectTestStates;

namespace cGitDiff.Tests.Bisect;

public sealed class BisectStripViewModelTests
{
    private readonly List<GitObjectId> shown = [];

    [Fact]
    public void While_testing_the_strip_reads_last_good_then_counts_around_the_commit_under_test_then_bad()
    {
        BisectStripViewModel strip = Strip(Testing() with { Left = 4, Right = 4 });

        Assert.False(strip.IsDone);
        Assert.Equal("1000000", strip.LastGood.ShortId);
        Assert.Equal("‹ 4", strip.LeftText);
        Assert.Equal("3000000", strip.Test!.ShortId);
        Assert.Equal("4 ›", strip.RightText);
        Assert.Equal("5000000", strip.Bad.ShortId);
        Assert.Equal(
            [BisectChipKind.Good, BisectChipKind.Test, BisectChipKind.Bad],
            [strip.LastGood.Kind, strip.Test.Kind, strip.Bad.Kind]);
    }

    [Fact]
    public void The_counts_follow_the_state_after_a_mark()
    {
        BisectStripViewModel strip = Strip(Testing() with { Left = 2, Right = 1 });

        Assert.Equal(("‹ 2", "1 ›"), (strip.LeftText, strip.RightText));
    }

    [Fact]
    public void The_count_tooltips_say_what_they_count_with_singular_and_plural()
    {
        BisectStripViewModel strip = Strip(Testing() with { Left = 1, Right = 3 });

        Assert.Equal("1 commit between the last good one and the commit under test", strip.LeftToolTip);
        Assert.Equal("3 commits between the commit under test and the bad one", strip.RightToolTip);
    }

    [Fact]
    public void Each_hash_says_what_it_is_and_shows_the_commit_message()
    {
        BisectStripViewModel strip = Strip(Testing());

        Assert.Equal("Last good — the good one", strip.LastGood.ToolTip);
        Assert.Equal("Checked out for testing — under test", strip.Test!.ToolTip);
        Assert.Equal("Bad — the bad one", strip.Bad.ToolTip);
    }

    [Fact]
    public void A_tooltip_without_a_known_message_is_just_the_role()
    {
        BisectStripViewModel strip = Strip(Testing() with { Headers = new Dictionary<GitObjectId, cGitDiff.Core.History.HistoryCommitHeader>() });

        Assert.Equal("Last good", strip.LastGood.ToolTip);
    }

    [Fact]
    public void Once_the_first_bad_commit_is_found_the_strip_says_so_and_drops_the_commit_under_test()
    {
        BisectStripViewModel strip = Strip(Found());

        Assert.True(strip.IsDone);
        Assert.Null(strip.Test);
        Assert.Equal("‹ first bad commit found ›", strip.DoneText);
        Assert.Equal(BisectChipKind.FirstBad, strip.Bad.Kind);
        Assert.Equal("First bad commit — the bad one", strip.Bad.ToolTip);
        Assert.Equal("1000000", strip.LastGood.ShortId);
    }

    [Fact]
    public void When_only_skipped_commits_are_left_the_strip_says_that_instead()
    {
        BisectStripViewModel strip = Strip(SkippedOnly());

        Assert.True(strip.IsDone);
        Assert.Null(strip.Test);
        Assert.Equal("‹ only skipped commits are left ›", strip.DoneText);
        Assert.Equal(BisectChipKind.Bad, strip.Bad.Kind);
    }

    [Fact]
    public async Task Clicking_a_hash_shows_that_commit()
    {
        BisectStripViewModel strip = Strip(Testing());

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)strip.LastGood.ShowCommand).ExecuteAsync(null);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)strip.Test!.ShowCommand).ExecuteAsync(null);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)strip.Bad.ShowCommand).ExecuteAsync(null);

        Assert.Equal([Good, Test, Bad], shown);
    }

    private BisectStripViewModel Strip(BisectState state)
    {
        return new BisectStripViewModel(state, id =>
        {
            shown.Add(id);
            return Task.CompletedTask;
        });
    }
}
