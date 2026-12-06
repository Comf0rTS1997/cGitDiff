using System.Globalization;
using System.Text.RegularExpressions;
using cGitDiff.Stash;

namespace cGitDiff.Tests.Stash;

/// <summary>The crash log entry of a fault of the toss: where it is written, its format and that a log that cannot be written does not throw.</summary>
public sealed class StashTossCrashLogTests : IDisposable
{
    private const string Timestamp = "yyyy-MM-dd HH:mm:ss zzz";
    private const string EntryPattern = @"^\[(?<time>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} [+-]\d{2}:\d{2})\] Non-fatal: the stash animation failed and was skipped\r?\n";
    private static readonly TimeSpan Recent = TimeSpan.FromMinutes(1);

    private readonly string folder = TempDirectory.Create("stash-toss-crash-log");

    public void Dispose()
    {
        TempDirectory.Delete(folder);
    }

    [Fact]
    public void A_fault_is_written_as_one_entry_in_the_format_of_the_apps_own_crash_log_and_names_the_fault()
    {
        string path = Path.Combine(folder, StashTossCrashLogFaults.LogFileName);
        var log = new StashTossCrashLogFaults(path);

        log.Report(new InvalidOperationException("the overlay broke"));

        string text = File.ReadAllText(path);
        Match entry = Regex.Match(text, EntryPattern);
        Assert.True(entry.Success, $"The entry does not start the way a crash log entry does: {text}");
        Assert.Contains("System.InvalidOperationException: the overlay broke", text, StringComparison.Ordinal);
        var written = DateTimeOffset.ParseExact(entry.Groups["time"].Value, Timestamp, CultureInfo.InvariantCulture);
        Assert.True(DateTimeOffset.Now - written < Recent);
        Assert.Single(Regex.Matches(text, @"(?m)^\["));
    }

    [Fact]
    public void The_timestamp_is_the_same_whatever_the_culture_of_the_thread()
    {
        string path = Path.Combine(folder, StashTossCrashLogFaults.LogFileName);
        var log = new StashTossCrashLogFaults(path);
        CultureInfo previous = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            log.Report(new InvalidOperationException("the overlay broke"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        Match entry = Regex.Match(File.ReadAllText(path), EntryPattern);
        Assert.True(entry.Success);
        var written = DateTimeOffset.ParseExact(entry.Groups["time"].Value, Timestamp, CultureInfo.InvariantCulture);
        Assert.True(DateTimeOffset.Now - written < Recent, "The year of the stamp follows the calendar of the thread.");
    }

    [Fact]
    public void A_second_fault_is_appended_after_the_first()
    {
        string path = Path.Combine(folder, StashTossCrashLogFaults.LogFileName);
        var log = new StashTossCrashLogFaults(path);

        log.Report(new InvalidOperationException("first"));
        log.Report(new ArgumentException("second"));

        string text = File.ReadAllText(path);
        Assert.Equal(2, Regex.Matches(text, @"(?m)^\[").Count);
        Assert.True(text.IndexOf("first", StringComparison.Ordinal) < text.IndexOf("second", StringComparison.Ordinal));
    }

    [Fact]
    public void A_log_that_cannot_be_written_does_not_throw_and_creates_its_folder_when_it_can()
    {
        string blocker = Path.Combine(folder, "a-file");
        File.WriteAllText(blocker, "not a folder");
        var blocked = new StashTossCrashLogFaults(Path.Combine(blocker, "inside", StashTossCrashLogFaults.LogFileName));
        string nested = Path.Combine(folder, "new", "folder", StashTossCrashLogFaults.LogFileName);

        blocked.Report(new InvalidOperationException("nowhere to go"));
        new StashTossCrashLogFaults(nested).Report(new InvalidOperationException("somewhere"));

        Assert.True(File.Exists(nested));
    }
}
