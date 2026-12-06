using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>One preset of the speed control with the words it shows.</summary>
public sealed record HistoryGlobalReplaySpeedItem(HistoryGlobalReplaySpeed Speed, string Label)
{
    public static IReadOnlyList<HistoryGlobalReplaySpeedItem> All { get; } =
    [
        new(HistoryGlobalReplaySpeed.HourPerSecond, "1 hour/s"),
        new(HistoryGlobalReplaySpeed.SixHoursPerSecond, "6 hours/s"),
        new(HistoryGlobalReplaySpeed.DayPerSecond, "1 day/s"),
        new(HistoryGlobalReplaySpeed.WeekPerSecond, "1 week/s"),
        new(HistoryGlobalReplaySpeed.MonthPerSecond, "1 month/s"),
        new(HistoryGlobalReplaySpeed.YearPerSecond, "1 year/s"),
    ];
}
