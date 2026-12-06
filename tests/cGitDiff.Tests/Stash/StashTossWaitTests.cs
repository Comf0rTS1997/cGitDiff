using cGitDiff.Stash;

namespace cGitDiff.Tests.Stash;

/// <summary>What a stash shows before its toss, read without any window: no cover for a quick stash, a cover that fades in and out for a slow one, and a toss only once it worked.</summary>
public sealed class StashTossWaitTests
{
    private const double Tolerance = 1e-6;
    private const double Frame = 1.0 / 60;
    private const double LongWaitSeconds = 5;

    // Steps the wait in frames for the given time, or until it is done, and gathers what happened on the way.
    private static StashTossWaitStep Run(StashTossWait wait, double seconds, StashTossOutcome outcome)
    {
        var steps = StashTossWaitStep.None;

        for (double time = 0; time < seconds - Tolerance && !wait.IsDone; time += Frame)
        {
            steps |= wait.Advance(Frame, outcome);
        }

        return steps;
    }

    private static StashTossWait Covered()
    {
        var wait = new StashTossWait(true, true);
        Run(wait, StashTossMotion.CoverDelaySeconds + StashTossMotion.CoverFadeInSeconds + Frame, StashTossOutcome.Pending);
        return wait;
    }

    [Fact]
    public void A_stash_that_never_ends_never_tosses()
    {
        var wait = new StashTossWait(true, true);

        StashTossWaitStep steps = Run(wait, LongWaitSeconds, StashTossOutcome.Pending);

        Assert.False(steps.HasFlag(StashTossWaitStep.Tossed));
        Assert.Equal(StashTossWaitPhase.Covered, wait.Phase);
        Assert.False(wait.IsDone);
    }

    [Fact]
    public void A_stash_that_works_within_the_named_delay_tosses_at_once_and_never_shows_a_cover()
    {
        var wait = new StashTossWait(true, true);
        Run(wait, StashTossMotion.CoverDelaySeconds - (2 * Frame), StashTossOutcome.Pending);

        StashTossWaitStep step = wait.Advance(Frame, StashTossOutcome.Succeeded);

        Assert.Equal(StashTossWaitStep.Tossed, step);
        Assert.True(wait.IsDone);
        Assert.Equal(0, wait.CoverOpacity);
    }

    [Fact]
    public void The_cover_shows_once_git_has_taken_the_named_delay_and_fades_in_within_the_named_time()
    {
        var wait = new StashTossWait(true, true);

        Assert.Equal(StashTossWaitStep.None, Run(wait, StashTossMotion.CoverDelaySeconds - Frame, StashTossOutcome.Pending));
        Assert.Equal(StashTossWaitStep.CoverShown, Run(wait, 2 * Frame, StashTossOutcome.Pending));

        double previous = wait.CoverOpacity;
        Assert.InRange(previous, 0, 1 - Tolerance);

        for (double time = 0; time < StashTossMotion.CoverFadeInSeconds + Frame; time += Frame)
        {
            wait.Advance(Frame, StashTossOutcome.Pending);
            Assert.True(wait.CoverOpacity >= previous, "The cover only fades in while git works.");
            previous = wait.CoverOpacity;
        }

        Assert.Equal(1, wait.CoverOpacity, Tolerance);
    }

    [Fact]
    public void A_stash_that_works_under_the_cover_tosses_at_once_and_the_cover_fades_out_in_the_named_time()
    {
        StashTossWait wait = Covered();

        Assert.Equal(StashTossWaitStep.Tossed, wait.Advance(Frame, StashTossOutcome.Succeeded));
        Assert.Equal(StashTossWaitPhase.Uncovering, wait.Phase);

        double previous = wait.CoverOpacity;
        var steps = StashTossWaitStep.None;
        int frames = 1;

        Assert.True(previous < 1, "The fade out starts on the frame the stash is known to have worked.");

        while (!wait.IsDone)
        {
            steps |= wait.Advance(Frame, StashTossOutcome.Succeeded);
            Assert.True(wait.CoverOpacity <= previous, "The cover only fades out once the stash is done.");
            previous = wait.CoverOpacity;
            frames++;
        }

        Assert.Equal(StashTossWaitStep.CoverGone, steps);
        Assert.Equal(0, wait.CoverOpacity);
        Assert.InRange(frames * Frame, StashTossMotion.CoverFadeOutSeconds, StashTossMotion.CoverFadeOutSeconds + (2 * Frame));
    }

    [Fact]
    public void A_stash_that_fails_under_the_cover_fades_it_out_and_never_tosses()
    {
        StashTossWait wait = Covered();

        StashTossWaitStep steps = Run(wait, 1, StashTossOutcome.Failed);

        Assert.Equal(StashTossWaitStep.CoverGone, steps);
        Assert.True(wait.IsDone);
    }

    [Fact]
    public void A_stash_that_fails_within_the_named_delay_ends_without_a_cover_or_a_toss()
    {
        var wait = new StashTossWait(true, true);
        Run(wait, StashTossMotion.CoverDelaySeconds / 2, StashTossOutcome.Pending);

        StashTossWaitStep step = wait.Advance(Frame, StashTossOutcome.Failed);

        Assert.Equal(StashTossWaitStep.None, step);
        Assert.True(wait.IsDone);
    }

    [Fact]
    public void A_stash_with_no_row_in_sight_never_shows_a_cover_and_tosses_once_it_worked()
    {
        var wait = new StashTossWait(false, true);

        Assert.Equal(StashTossWaitStep.None, Run(wait, LongWaitSeconds, StashTossOutcome.Pending));
        Assert.Equal(StashTossWaitPhase.Waiting, wait.Phase);
        Assert.Equal(StashTossWaitStep.Tossed, wait.Advance(Frame, StashTossOutcome.Succeeded));
        Assert.True(wait.IsDone);
    }

    [Fact]
    public void Without_fades_the_cover_shows_whole_at_once_and_goes_with_the_end_of_the_stash()
    {
        var wait = new StashTossWait(true, false);

        Assert.Equal(StashTossWaitStep.CoverShown, Run(wait, StashTossMotion.CoverDelaySeconds + Frame, StashTossOutcome.Pending));
        Assert.Equal(1, wait.CoverOpacity);
        Assert.Equal(StashTossWaitStep.Tossed | StashTossWaitStep.CoverGone, wait.Advance(Frame, StashTossOutcome.Succeeded));
        Assert.True(wait.IsDone);
        Assert.Equal(0, wait.CoverOpacity);
    }

    [Fact]
    public void A_done_wait_reports_nothing_more()
    {
        var wait = new StashTossWait(true, true);
        wait.Advance(Frame, StashTossOutcome.Succeeded);

        Assert.Equal(StashTossWaitStep.None, wait.Advance(Frame, StashTossOutcome.Succeeded));
        Assert.Equal(StashTossWaitStep.None, wait.Advance(Frame, StashTossOutcome.Failed));
    }

    [Fact]
    public void The_delay_and_the_fades_are_short()
    {
        Assert.InRange(StashTossMotion.CoverDelaySeconds, 0.1, 0.2);
        Assert.InRange(StashTossMotion.CoverFadeInSeconds, 0.05, 0.2);
        Assert.InRange(StashTossMotion.CoverFadeOutSeconds, 0.05, 0.2);
    }
}
