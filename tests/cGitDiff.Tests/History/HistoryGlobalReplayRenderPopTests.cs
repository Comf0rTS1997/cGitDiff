using cGitDiff.Core.History;
using cGitDiff.History;
using static cGitDiff.Tests.History.HistoryGlobalReplayRenderKit;

namespace cGitDiff.Tests.History;

/// <summary>R8: which nodes pop in at a frame, how many at most, and when none do.</summary>
public sealed class HistoryGlobalReplayRenderPopTests
{
    private const int PlanSize = 400;
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);

    [Fact]
    public void A_first_frame_starts_no_pop_whatever_it_reveals()
    {
        var pops = new HistoryGlobalRevealPops();

        pops.Update(RevealOf(PlanOfSize(), 120), TimeSpan.Zero, true);

        Assert.False(pops.IsAnimating);
    }

    [Fact]
    public void Growth_starts_a_pop_for_each_new_rank_that_runs_from_nothing_to_whole_in_the_duration()
    {
        HistoryGlobalReplayPlan plan = PlanOfSize();
        var pops = new HistoryGlobalRevealPops();
        var active = new List<HistoryGlobalRevealPop>();
        pops.Update(RevealOf(plan, 10), TimeSpan.Zero, true);

        pops.Update(RevealOf(plan, 14), Frame, true);
        pops.CopyActive(Frame, active);
        Assert.Equal([10, 11, 12, 13], active.Select(pop => pop.Rank));
        Assert.All(active, pop => Assert.Equal(0, pop.Progress));

        TimeSpan half = Frame + (HistoryGlobalRevealPops.Duration / 2);
        pops.Update(RevealOf(plan, 14), half, true);
        pops.CopyActive(half, active);
        Assert.All(active, pop => Assert.Equal(0.5, pop.Progress, 6));

        TimeSpan end = Frame + HistoryGlobalRevealPops.Duration;
        pops.Update(RevealOf(plan, 14), end, true);
        Assert.False(pops.IsAnimating);
    }

    [Fact]
    public void A_big_jump_pops_only_the_newest_ranks_up_to_the_limit()
    {
        HistoryGlobalReplayPlan plan = PlanOfSize();
        var pops = new HistoryGlobalRevealPops();
        var active = new List<HistoryGlobalRevealPop>();
        pops.Update(RevealOf(plan, 5), TimeSpan.Zero, true);

        pops.Update(RevealOf(plan, 305), Frame, true);
        pops.CopyActive(Frame, active);

        Assert.Equal(HistoryGlobalRevealPops.PopLimit, active.Count);
        Assert.Equal(Enumerable.Range(305 - HistoryGlobalRevealPops.PopLimit, HistoryGlobalRevealPops.PopLimit), active.Select(pop => pop.Rank));
    }

    [Fact]
    public void Many_small_steps_in_a_row_never_keep_more_than_the_newest_limit_of_pops()
    {
        HistoryGlobalReplayPlan plan = PlanOfSize();
        var pops = new HistoryGlobalRevealPops();
        var active = new List<HistoryGlobalRevealPop>();
        pops.Update(RevealOf(plan, 1), TimeSpan.Zero, true);

        for (int step = 1; step <= 8; step++)
        {
            TimeSpan now = Frame * step;
            pops.Update(RevealOf(plan, 1 + (10 * step)), now, true);
            pops.CopyActive(now, active);
            Assert.True(active.Count <= HistoryGlobalRevealPops.PopLimit);
        }

        Assert.Equal(Enumerable.Range(81 - HistoryGlobalRevealPops.PopLimit, HistoryGlobalRevealPops.PopLimit), active.Select(pop => pop.Rank));
    }

    [Fact]
    public void A_seek_back_starts_no_pop_and_drops_the_running_ones()
    {
        HistoryGlobalReplayPlan plan = PlanOfSize();
        var pops = new HistoryGlobalRevealPops();
        pops.Update(RevealOf(plan, 50), TimeSpan.Zero, true);
        pops.Update(RevealOf(plan, 60), Frame, true);
        Assert.True(pops.IsAnimating);

        pops.Update(RevealOf(plan, 20), Frame * 2, true);

        Assert.False(pops.IsAnimating);
    }

    [Fact]
    public void Growth_after_a_seek_back_pops_again()
    {
        HistoryGlobalReplayPlan plan = PlanOfSize();
        var pops = new HistoryGlobalRevealPops();
        pops.Update(RevealOf(plan, 50), TimeSpan.Zero, true);
        pops.Update(RevealOf(plan, 20), Frame, true);

        pops.Update(RevealOf(plan, 25), Frame * 2, true);

        Assert.True(pops.IsAnimating);
    }

    [Fact]
    public void No_pop_runs_when_animations_are_off()
    {
        HistoryGlobalReplayPlan plan = PlanOfSize();
        var pops = new HistoryGlobalRevealPops();
        pops.Update(RevealOf(plan, 10), TimeSpan.Zero, false);

        pops.Update(RevealOf(plan, 40), Frame, false);

        Assert.False(pops.IsAnimating);
        Assert.Equal(40, pops.SettledCount(RevealOf(plan, 40)));
    }

    [Fact]
    public void A_new_plan_or_no_reveal_resets_the_tracking()
    {
        HistoryGlobalReplayPlan plan = PlanOfSize();
        var pops = new HistoryGlobalRevealPops();
        pops.Update(RevealOf(plan, 10), TimeSpan.Zero, true);
        pops.Update(RevealOf(plan, 20), Frame, true);

        pops.Update(RevealOf(PlanOfSize(), 90), Frame * 2, true);
        Assert.False(pops.IsAnimating);

        pops.Update(RevealOf(PlanOfSize(), 91), Frame * 3, true);
        pops.Update(null, Frame * 4, true);
        Assert.False(pops.IsAnimating);
    }

    [Fact]
    public void Nodes_below_the_lowest_running_pop_are_settled_and_the_popping_ones_are_not()
    {
        HistoryGlobalReplayPlan plan = PlanOfSize();
        var pops = new HistoryGlobalRevealPops();
        pops.Update(RevealOf(plan, 30), TimeSpan.Zero, true);
        pops.Update(RevealOf(plan, 34), Frame, true);
        pops.Update(RevealOf(plan, 37), Frame * 2, true);

        Assert.Equal(30, pops.SettledCount(RevealOf(plan, 37)));

        pops.Update(RevealOf(plan, 37), Frame + HistoryGlobalRevealPops.Duration, true);

        Assert.Equal(34, pops.SettledCount(RevealOf(plan, 37)));

        pops.Update(RevealOf(plan, 37), (Frame * 2) + HistoryGlobalRevealPops.Duration, true);

        Assert.Equal(37, pops.SettledCount(RevealOf(plan, 37)));
    }

    [Fact]
    public void The_pop_grows_from_nothing_past_its_size_and_settles_at_it()
    {
        double[] scales = [.. Enumerable.Range(0, 101).Select(step => HistoryGlobalRevealPops.ScaleAt(step / 100.0))];

        Assert.Equal(0, scales[0], 9);
        Assert.Equal(1, scales[^1], 9);
        Assert.True(scales.Max() > 1.05, "The pop should overshoot its size.");
        Assert.True(scales.Max() < 1.3, "The overshoot should stay small.");
        Assert.True(scales[10] > 0, "The pop should be growing early.");
    }

    private static HistoryGlobalReplayPlan PlanOfSize()
    {
        using HistoryGlobalLayout layout = LayoutOf(HistoryGlobalTestKit.Linear(PlanSize));
        return PlanOf(layout);
    }

    private static HistoryGlobalReveal RevealOf(HistoryGlobalReplayPlan plan, int count)
    {
        return new HistoryGlobalReveal(plan, count);
    }
}
