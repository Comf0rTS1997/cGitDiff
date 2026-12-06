using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace cGitDiff.Stash;

/// <summary>Where a fault of the toss animation is reported, since the animation must never stop a stash.</summary>
public interface IStashTossFaultLog
{
    void Report(Exception fault);
}

/// <summary>The line between a fault of the animation, which is contained, and a fatal one, which must reach the runtime.</summary>
internal static class StashTossFaults
{
    /// <summary>True for a fault no decorative animation may absorb.</summary>
    public static bool IsCritical(Exception fault)
    {
        return fault is OutOfMemoryException or InsufficientExecutionStackException or SEHException or AccessViolationException;
    }
}

/// <summary>Reports a fault to the trace only, for a toss that has no app around it.</summary>
internal sealed class StashTossTraceFaults : IStashTossFaultLog
{
    public void Report(Exception fault)
    {
        Trace.TraceError($"The stash animation failed and was skipped: {fault}");
    }
}

/// <summary>Reports a fault to the trace and appends it to a crash log, and never throws itself.</summary>
public sealed class StashTossCrashLogFaults : IStashTossFaultLog
{
    public const string LogFileName = "crash.log";

    private const int MaxLogCharacters = 256 * 1024;

    // The format of the crash entries the app itself writes, so one log reads one way.
    private const string TimestampFormat = "yyyy-MM-dd HH:mm:ss zzz";
    private const string Source = "Non-fatal: the stash animation failed and was skipped";

    private readonly string logPath;

    public StashTossCrashLogFaults(string logPath)
    {
        this.logPath = logPath;
    }

    public void Report(Exception fault)
    {
        Trace.TraceError($"{Source}: {fault}");
        string timestamp = DateTimeOffset.Now.ToString(TimestampFormat, CultureInfo.InvariantCulture);
        string entry = $"[{timestamp}] {Source}{Environment.NewLine}{fault}{Environment.NewLine}{Environment.NewLine}";

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            AppCrashLog.Append(logPath, entry, MaxLogCharacters);
        }
        catch (Exception writeFailure) when (writeFailure is IOException or UnauthorizedAccessException)
        {
            Trace.TraceError($"The crash log {logPath} could not be written: {writeFailure.Message}");
        }
    }
}
