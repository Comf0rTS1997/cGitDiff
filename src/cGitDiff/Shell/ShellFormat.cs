using cGitDiff.Core.Git;

namespace cGitDiff.Shell;

/// <summary>Short texts the shell surfaces share: abbreviated ids and ages like "3 hours ago".</summary>
public static class ShellFormat
{
    public const int ShortIdLength = 7;

    private const int SecondsPerMinute = 60;
    private const int MinutesPerHour = 60;
    private const int HoursPerDay = 24;
    private const int DaysPerMonth = 30;
    private const int DaysPerYear = 365;
    private const string JustNow = "just now";

    public static string ShortId(GitObjectId id)
    {
        return id.IsEmpty ? string.Empty : id.ToShortString(ShortIdLength);
    }

    public static string Age(DateTimeOffset moment, DateTimeOffset now)
    {
        var elapsed = now - moment;
        if (elapsed.TotalSeconds < SecondsPerMinute)
        {
            return JustNow;
        }

        if (elapsed.TotalMinutes < MinutesPerHour)
        {
            return Plural((int)elapsed.TotalMinutes, "minute");
        }

        if (elapsed.TotalHours < HoursPerDay)
        {
            return Plural((int)elapsed.TotalHours, "hour");
        }

        if (elapsed.TotalDays < DaysPerMonth)
        {
            return Plural((int)elapsed.TotalDays, "day");
        }

        return elapsed.TotalDays < DaysPerYear ? Plural((int)(elapsed.TotalDays / DaysPerMonth), "month") : Plural((int)(elapsed.TotalDays / DaysPerYear), "year");
    }

    private static string Plural(int count, string unit)
    {
        return count == 1 ? $"1 {unit} ago" : $"{count} {unit}s ago";
    }
}
