using System.Globalization;

namespace cGitDiff.History;

/// <summary>Writes commit times the way the list shows them: a short age, with the exact time as a tooltip.</summary>
public static class HistoryTimeText
{
    private const int SecondsPerMinute = 60;
    private const int MinutesPerHour = 60;
    private const int HoursPerDay = 24;
    private const int DaysPerWeek = 7;
    private const int DaysAsWeeksFrom = 14;
    private const int DaysAsMonthsFrom = 60;
    private const int DaysPerMonth = 30;
    private const int DaysPerYear = 365;
    private const string DateFormat = "MMM d, yyyy";
    private const string TimeFormat = "t";

    public static string Age(DateTimeOffset time, DateTimeOffset now)
    {
        TimeSpan age = now - time;

        if (age.TotalSeconds < SecondsPerMinute)
        {
            return "just now";
        }

        if (age.TotalMinutes < MinutesPerHour)
        {
            return $"{(int)age.TotalMinutes} min ago";
        }

        if (age.TotalHours < HoursPerDay)
        {
            return $"{(int)age.TotalHours} h ago";
        }

        return AgeInDays((int)age.TotalDays);
    }

    public static string Exact(DateTimeOffset time)
    {
        DateTimeOffset local = time.ToLocalTime();
        return $"{local.ToString(DateFormat, CultureInfo.CurrentCulture)}, {local.ToString(TimeFormat, CultureInfo.CurrentCulture)}";
    }

    private static string AgeInDays(int days)
    {
        return days switch
        {
            1 => "yesterday",
            < DaysAsWeeksFrom => $"{days} days ago",
            < DaysAsMonthsFrom => $"{days / DaysPerWeek} weeks ago",
            < DaysPerYear => $"{days / DaysPerMonth} months ago",
            < 2 * DaysPerYear => "1 year ago",
            _ => $"{days / DaysPerYear} years ago",
        };
    }
}
