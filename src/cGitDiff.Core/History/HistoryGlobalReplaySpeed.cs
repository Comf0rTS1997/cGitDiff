namespace cGitDiff.Core.History;

/// <summary>How much history one second of playback covers.</summary>
public enum HistoryGlobalReplaySpeed
{
    HourPerSecond,
    SixHoursPerSecond,
    DayPerSecond,
    WeekPerSecond,
    MonthPerSecond,
    YearPerSecond,
}
