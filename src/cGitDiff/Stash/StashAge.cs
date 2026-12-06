namespace cGitDiff.Stash;

/// <summary>Formats how long ago a stash was made, in the short words a status bar list needs.</summary>
public static class StashAge
{
    private const int SecondsPerMinute = 60;
    private const int MinutesPerHour = 60;
    private const int HoursPerDay = 24;
    private const int DaysPerMonth = 30;
    private const int DaysPerYear = 365;

    public static string Format(DateTimeOffset time, DateTimeOffset now)
    {
        var elapsed = now - time;
        if (elapsed.TotalSeconds < SecondsPerMinute)
        {
            return "just now";
        }

        if (elapsed.TotalMinutes < MinutesPerHour)
        {
            return Unit((int)elapsed.TotalMinutes, "minute");
        }

        if (elapsed.TotalHours < HoursPerDay)
        {
            return Unit((int)elapsed.TotalHours, "hour");
        }

        if (elapsed.TotalDays < DaysPerMonth)
        {
            return Unit((int)elapsed.TotalDays, "day");
        }

        return elapsed.TotalDays < DaysPerYear ? Unit((int)(elapsed.TotalDays / DaysPerMonth), "month") : Unit((int)(elapsed.TotalDays / DaysPerYear), "year");
    }

    private static string Unit(int count, string name)
    {
        return count == 1 ? $"1 {name} ago" : $"{count} {name}s ago";
    }
}
