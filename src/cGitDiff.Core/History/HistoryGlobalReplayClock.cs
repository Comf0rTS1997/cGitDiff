namespace cGitDiff.Core.History;

/// <summary>The calendar-time pacing of a replay: how fast history plays and how a quiet stretch is skipped; pure arithmetic, no state.</summary>
public static class HistoryGlobalReplayClock
{
    /// <summary>The longest a quiet stretch may keep the screen waiting for the next commit, in wall-clock seconds.</summary>
    public const double MaxQuietWaitSeconds = 1.0;

    /// <summary>The wall-clock lead the clock leaves before the next commit after it skipped a quiet stretch.</summary>
    public const double LeadInSeconds = 0.25;

    /// <summary>The playing time the default speed aims for when it plays the whole span.</summary>
    public const double DefaultPlaySeconds = 60.0;

    private const long HourSeconds = 3_600;
    private const long SixHoursSeconds = 21_600;
    private const long DaySeconds = 86_400;
    private const long WeekSeconds = 604_800;
    private const long MonthSeconds = 2_629_746;
    private const long YearSeconds = 31_556_952;

    private static readonly HistoryGlobalReplaySpeed[] Presets = Enum.GetValues<HistoryGlobalReplaySpeed>();

    /// <summary>How many seconds of history pass in one second of playback.</summary>
    public static long ReplaySecondsPerSecond(HistoryGlobalReplaySpeed speed)
    {
        return speed switch
        {
            HistoryGlobalReplaySpeed.HourPerSecond => HourSeconds,
            HistoryGlobalReplaySpeed.SixHoursPerSecond => SixHoursSeconds,
            HistoryGlobalReplaySpeed.DayPerSecond => DaySeconds,
            HistoryGlobalReplaySpeed.WeekPerSecond => WeekSeconds,
            HistoryGlobalReplaySpeed.MonthPerSecond => MonthSeconds,
            HistoryGlobalReplaySpeed.YearPerSecond => YearSeconds,
            _ => throw new ArgumentOutOfRangeException(nameof(speed), speed, "Unknown replay speed."),
        };
    }

    /// <summary>The preset that plays the whole span closest to one minute, measured on a log scale; the slowest preset for an empty span.</summary>
    public static HistoryGlobalReplaySpeed DefaultSpeed(long spanSeconds)
    {
        HistoryGlobalReplaySpeed best = Presets[0];

        if (spanSeconds <= 0)
        {
            return best;
        }

        double bestDistance = double.PositiveInfinity;

        foreach (HistoryGlobalReplaySpeed speed in Presets)
        {
            double playSeconds = (double)spanSeconds / ReplaySecondsPerSecond(speed);
            double distance = Math.Abs(Math.Log(playSeconds / DefaultPlaySeconds));

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = speed;
            }
        }

        return best;
    }

    /// <summary>The replay time after the wall time passed, skipping ahead when the next commit is more than a second of playback away; never past the end of the plan.</summary>
    public static long Advance(HistoryGlobalReplayPlan plan, long replaySeconds, TimeSpan wallElapsed, HistoryGlobalReplaySpeed speed)
    {
        ArgumentNullException.ThrowIfNull(plan);

        if (plan.Count == 0)
        {
            return replaySeconds;
        }

        if (wallElapsed <= TimeSpan.Zero)
        {
            return Math.Min(replaySeconds, plan.EndSeconds);
        }

        double rate = ReplaySecondsPerSecond(speed);
        double proposed = replaySeconds + (rate * wallElapsed.TotalSeconds);
        double target = SkipQuietStretch(plan, replaySeconds, proposed, rate);

        if (target >= plan.EndSeconds)
        {
            return plan.EndSeconds;
        }

        return (long)Math.Round(target, MidpointRounding.AwayFromZero);
    }

    private static double SkipQuietStretch(HistoryGlobalReplayPlan plan, long replaySeconds, double proposed, double rate)
    {
        int revealed = plan.CountAt(replaySeconds);

        if (revealed >= plan.Count)
        {
            return proposed;
        }

        long next = plan.SecondsAt(revealed);
        bool isQuiet = proposed < next && next - replaySeconds > rate * MaxQuietWaitSeconds;
        return isQuiet ? Math.Max(proposed, next - (rate * LeadInSeconds)) : proposed;
    }
}
