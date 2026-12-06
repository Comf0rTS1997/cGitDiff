using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryGlobalReplayClockTests
{
    private const long Hour = 3_600;
    private const long Day = 86_400;
    private const long Week = 604_800;
    private const long Year = 31_556_952;
    private const double DefaultPlayTarget = 60;
    private const int FrameMilliseconds = 16;
    private const int SimulationFrameLimit = 200_000;
    private const int DenseCommits = 5_000;
    private const long DenseStep = 1_000;
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(FrameMilliseconds);

    public static TheoryData<HistoryGlobalReplaySpeed, long> Presets => new()
    {
        { HistoryGlobalReplaySpeed.HourPerSecond, 3_600 },
        { HistoryGlobalReplaySpeed.SixHoursPerSecond, 21_600 },
        { HistoryGlobalReplaySpeed.DayPerSecond, 86_400 },
        { HistoryGlobalReplaySpeed.WeekPerSecond, 604_800 },
        { HistoryGlobalReplaySpeed.MonthPerSecond, 2_629_746 },
        { HistoryGlobalReplaySpeed.YearPerSecond, 31_556_952 },
    };

    [Theory]
    [MemberData(nameof(Presets))]
    public void Every_preset_covers_its_calendar_span_in_one_second(HistoryGlobalReplaySpeed speed, long expected)
    {
        Assert.Equal(expected, HistoryGlobalReplayClock.ReplaySecondsPerSecond(speed));
    }

    [Fact]
    public void The_presets_get_faster_one_after_the_other()
    {
        long previous = 0;

        foreach (HistoryGlobalReplaySpeed speed in Enum.GetValues<HistoryGlobalReplaySpeed>())
        {
            long rate = HistoryGlobalReplayClock.ReplaySecondsPerSecond(speed);
            Assert.True(rate > previous, $"{speed} is not faster than the preset before it.");
            previous = rate;
        }
    }

    [Fact]
    public void An_unknown_preset_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HistoryGlobalReplayClock.ReplaySecondsPerSecond((HistoryGlobalReplaySpeed)99));
    }

    [Theory]
    [InlineData(0L, HistoryGlobalReplaySpeed.HourPerSecond)]
    [InlineData(-5L, HistoryGlobalReplaySpeed.HourPerSecond)]
    [InlineData(600L, HistoryGlobalReplaySpeed.HourPerSecond)]
    [InlineData(Hour, HistoryGlobalReplaySpeed.HourPerSecond)]
    [InlineData(Day, HistoryGlobalReplaySpeed.HourPerSecond)]
    [InlineData(Week, HistoryGlobalReplaySpeed.SixHoursPerSecond)]
    [InlineData(Year, HistoryGlobalReplaySpeed.WeekPerSecond)]
    [InlineData(10 * Year, HistoryGlobalReplaySpeed.MonthPerSecond)]
    [InlineData(100 * Year, HistoryGlobalReplaySpeed.YearPerSecond)]
    [InlineData(long.MaxValue, HistoryGlobalReplaySpeed.YearPerSecond)]
    public void The_default_speed_plays_a_short_medium_or_huge_span_with_the_nearest_preset(long span, HistoryGlobalReplaySpeed expected)
    {
        Assert.Equal(expected, HistoryGlobalReplayClock.DefaultSpeed(span));
    }

    [Fact]
    public void The_default_speed_is_the_preset_nearest_to_a_minute_on_a_log_scale_for_every_span()
    {
        for (long span = 1; span < 40 * Year; span = (span * 5 / 4) + 1)
        {
            HistoryGlobalReplaySpeed chosen = HistoryGlobalReplayClock.DefaultSpeed(span);
            double chosenDistance = DistanceFromTarget(span, chosen);

            foreach (HistoryGlobalReplaySpeed other in Enum.GetValues<HistoryGlobalReplaySpeed>())
            {
                Assert.True(chosenDistance <= DistanceFromTarget(span, other), $"{other} fits a span of {span} s better than {chosen}.");
            }
        }
    }

    [Fact]
    public void The_default_speed_gets_faster_as_the_span_grows()
    {
        HistoryGlobalReplaySpeed previous = HistoryGlobalReplaySpeed.HourPerSecond;

        for (long span = 1; span < 400 * Year; span = (span * 5 / 4) + 1)
        {
            HistoryGlobalReplaySpeed speed = HistoryGlobalReplayClock.DefaultSpeed(span);
            Assert.True(speed >= previous, $"A span of {span} s chose a slower preset than a shorter one.");
            previous = speed;
        }
    }

    [Fact]
    public void Time_passes_at_the_chosen_speed_when_the_next_commit_is_near()
    {
        HistoryGlobalReplayPlan plan = DensePlan(DenseCommits, DenseStep);

        Assert.Equal(7_200, HistoryGlobalReplayClock.Advance(plan, 3_600, TimeSpan.FromSeconds(1), HistoryGlobalReplaySpeed.HourPerSecond));
        Assert.Equal(DenseStep + 86_400, HistoryGlobalReplayClock.Advance(plan, DenseStep, TimeSpan.FromSeconds(1), HistoryGlobalReplaySpeed.DayPerSecond));
    }

    [Fact]
    public void Time_stands_still_when_no_wall_time_passed()
    {
        HistoryGlobalReplayPlan plan = PlanOf(0, 100_000);

        foreach (HistoryGlobalReplaySpeed speed in Enum.GetValues<HistoryGlobalReplaySpeed>())
        {
            Assert.Equal(40, HistoryGlobalReplayClock.Advance(plan, 40, TimeSpan.Zero, speed));
            Assert.Equal(40, HistoryGlobalReplayClock.Advance(plan, 40, TimeSpan.FromSeconds(-1), speed));
        }
    }

    [Fact]
    public void A_quiet_stretch_is_skipped_to_a_short_lead_in_before_the_next_commit()
    {
        HistoryGlobalReplayPlan plan = PlanOf(0, 100_000);
        const long leadIn = 900;

        long position = HistoryGlobalReplayClock.Advance(plan, 0, Frame, HistoryGlobalReplaySpeed.HourPerSecond);

        Assert.Equal(100_000 - leadIn, position);
        Assert.Equal(1, plan.CountAt(position));
    }

    [Fact]
    public void After_the_skip_the_next_commit_shows_within_the_lead_in_of_wall_time()
    {
        HistoryGlobalReplayPlan plan = PlanOf(0, 100_000);
        long position = HistoryGlobalReplayClock.Advance(plan, 0, Frame, HistoryGlobalReplaySpeed.HourPerSecond);
        TimeSpan waited = TimeSpan.Zero;

        for (int frame = 0; frame < SimulationFrameLimit && plan.CountAt(position) < plan.Count; frame++)
        {
            position = HistoryGlobalReplayClock.Advance(plan, position, Frame, HistoryGlobalReplaySpeed.HourPerSecond);
            waited += Frame;
        }

        Assert.Equal(plan.Count, plan.CountAt(position));
        Assert.InRange(waited.TotalSeconds, 0.2, 0.3);
    }

    [Fact]
    public void A_gap_of_exactly_one_second_of_playback_is_not_skipped_and_one_second_more_is()
    {
        long rate = HistoryGlobalReplayClock.ReplaySecondsPerSecond(HistoryGlobalReplaySpeed.HourPerSecond);
        HistoryGlobalReplayPlan atLimit = PlanOf(0, rate);
        HistoryGlobalReplayPlan beyondLimit = PlanOf(0, rate + 1);

        Assert.Equal(58, HistoryGlobalReplayClock.Advance(atLimit, 0, Frame, HistoryGlobalReplaySpeed.HourPerSecond));
        Assert.Equal(rate + 1 - (rate / 4), HistoryGlobalReplayClock.Advance(beyondLimit, 0, Frame, HistoryGlobalReplaySpeed.HourPerSecond));
    }

    [Fact]
    public void A_long_frame_that_lands_nearer_than_the_lead_in_is_not_pulled_back()
    {
        HistoryGlobalReplayPlan plan = PlanOf(0, 100_000);

        long position = HistoryGlobalReplayClock.Advance(plan, 0, TimeSpan.FromSeconds(27.64), HistoryGlobalReplaySpeed.HourPerSecond);

        Assert.Equal(99_504, position);
    }

    [Fact]
    public void A_frame_that_runs_past_the_next_commit_does_not_skip()
    {
        HistoryGlobalReplayPlan plan = PlanOf(0, 100_000, 100_100, 5_000_000);

        long position = HistoryGlobalReplayClock.Advance(plan, 0, TimeSpan.FromSeconds(30), HistoryGlobalReplaySpeed.HourPerSecond);

        Assert.Equal(108_000, position);
    }

    [Fact]
    public void The_replay_never_runs_past_the_last_commit()
    {
        HistoryGlobalReplayPlan plan = PlanOf(0, 1_000, 2_000);

        Assert.Equal(2_000, HistoryGlobalReplayClock.Advance(plan, 1_500, TimeSpan.FromSeconds(10), HistoryGlobalReplaySpeed.HourPerSecond));
        Assert.Equal(2_000, HistoryGlobalReplayClock.Advance(plan, 2_000, Frame, HistoryGlobalReplaySpeed.YearPerSecond));
        Assert.Equal(2_000, HistoryGlobalReplayClock.Advance(plan, 5_000, Frame, HistoryGlobalReplaySpeed.HourPerSecond));
        Assert.Equal(2_000, HistoryGlobalReplayClock.Advance(plan, 0, TimeSpan.MaxValue, HistoryGlobalReplaySpeed.YearPerSecond));
    }

    [Fact]
    public void The_position_is_rounded_to_the_nearest_second()
    {
        HistoryGlobalReplayPlan plan = PlanOf(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10_000_000);

        long month = HistoryGlobalReplayClock.Advance(plan, 5, TimeSpan.FromMilliseconds(1), HistoryGlobalReplaySpeed.MonthPerSecond);

        Assert.Equal(5 + 2_630, month);
    }

    [Fact]
    public void A_plan_without_commits_leaves_the_position_alone()
    {
        HistoryGlobalReplayPlan plan = PlanOf();

        Assert.Equal(77, HistoryGlobalReplayClock.Advance(plan, 77, Frame, HistoryGlobalReplaySpeed.DayPerSecond));
    }

    [Fact]
    public void Changing_the_speed_never_moves_the_position_by_itself()
    {
        HistoryGlobalReplayPlan plan = DensePlan(DenseCommits, DenseStep);
        long position = HistoryGlobalReplayClock.Advance(plan, DenseStep, Frame, HistoryGlobalReplaySpeed.HourPerSecond);

        foreach (HistoryGlobalReplaySpeed speed in Enum.GetValues<HistoryGlobalReplaySpeed>())
        {
            double rate = HistoryGlobalReplayClock.ReplaySecondsPerSecond(speed);
            long expected = position + (long)Math.Round(rate * Frame.TotalSeconds, MidpointRounding.AwayFromZero);

            Assert.Equal(position, HistoryGlobalReplayClock.Advance(plan, position, TimeSpan.Zero, speed));
            Assert.Equal(expected, HistoryGlobalReplayClock.Advance(plan, position, Frame, speed));
        }
    }

    [Fact]
    public void The_position_never_goes_back_over_a_long_playback()
    {
        HistoryGlobalReplayPlan plan = PlanOf(0, 5, 100_000, 100_005, 90_000_000);
        long position = plan.StartSeconds;

        foreach (HistoryGlobalReplaySpeed speed in Enum.GetValues<HistoryGlobalReplaySpeed>())
        {
            for (int frame = 0; frame < 2_000; frame++)
            {
                long next = HistoryGlobalReplayClock.Advance(plan, position, Frame, speed);
                Assert.True(next >= position);
                position = next;
            }
        }
    }

    [Fact]
    public void A_whole_replay_never_leaves_the_screen_waiting_more_than_a_second_for_the_next_commit()
    {
        HistoryGlobalReplayPlan plan = PlanOf(0, 4, 8, 3 * Year, (3 * Year) + 6, (3 * Year) + 9, (3 * Year) + (Year / 2), (4 * Year) + 100);
        HistoryGlobalReplaySpeed speed = HistoryGlobalReplayClock.DefaultSpeed(plan.EndSeconds - plan.StartSeconds);
        long position = plan.StartSeconds;
        int shown = plan.CountAt(position);
        TimeSpan sinceChange = TimeSpan.Zero;
        TimeSpan longestWait = TimeSpan.Zero;
        TimeSpan total = TimeSpan.Zero;

        for (int frame = 0; frame < SimulationFrameLimit && position < plan.EndSeconds; frame++)
        {
            position = HistoryGlobalReplayClock.Advance(plan, position, Frame, speed);
            sinceChange += Frame;
            total += Frame;

            if (plan.CountAt(position) != shown)
            {
                shown = plan.CountAt(position);
                longestWait = TimeSpan.FromTicks(Math.Max(longestWait.Ticks, sinceChange.Ticks));
                sinceChange = TimeSpan.Zero;
            }
        }

        Assert.Equal(plan.EndSeconds, position);
        Assert.Equal(plan.Count, shown);
        Assert.True(longestWait.TotalSeconds <= HistoryGlobalReplayClock.MaxQuietWaitSeconds + Frame.TotalSeconds, $"The screen waited {longestWait.TotalSeconds:F2} s for a commit.");
        Assert.True(total.TotalSeconds < plan.Count * HistoryGlobalReplayClock.MaxQuietWaitSeconds, $"The replay took {total.TotalSeconds:F1} s.");
    }

    private static double DistanceFromTarget(long span, HistoryGlobalReplaySpeed speed)
    {
        double playSeconds = (double)span / HistoryGlobalReplayClock.ReplaySecondsPerSecond(speed);
        return Math.Abs(Math.Log(playSeconds / DefaultPlayTarget));
    }

    private static HistoryGlobalReplayPlan DensePlan(int count, long step)
    {
        return PlanOf([.. Enumerable.Range(0, count).Select(index => index * step)]);
    }

    private static HistoryGlobalReplayPlan PlanOf(params long[] oldestFirst)
    {
        var newestFirst = new List<HistoryCommitHeader>(oldestFirst.Length);

        for (int index = oldestFirst.Length - 1; index >= 0; index--)
        {
            string[] parents = index > 0 ? [$"c{index - 1}"] : [];
            newestFirst.Add(HistoryGlobalReplayPlanFixture.Commit($"c{index}", oldestFirst[index], parents));
        }

        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(newestFirst);
        return fixture.Plan;
    }
}
