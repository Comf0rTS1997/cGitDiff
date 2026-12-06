using System.ComponentModel;

namespace cGitDiff.Core.Git;

/// <summary>Kills a git process tree and tells a kill that lost a race with the exit apart from a real failure.</summary>
internal static class GitProcessKill
{
    /// <summary>How long a failed kill waits to see the process exit before it counts as a real failure.</summary>
    public static readonly TimeSpan ExitConfirmTimeout = TimeSpan.FromSeconds(5);

    private const int AccessDeniedErrorCode = 5;

    /// <summary>False when the kill failed only because the process was already exiting; a failure on a process that keeps running is thrown.</summary>
    public static bool TryKill(Action kill, Func<TimeSpan, bool> exitedWithin)
    {
        try
        {
            kill();
            return true;
        }
        catch (Exception exception) when (LooksLikeRaceWithExit(exception))
        {
            if (exitedWithin(ExitConfirmTimeout))
            {
                return false;
            }

            throw;
        }
    }

    // A process that is exiting cannot be opened for termination: Windows says access denied, and a process already gone says invalid operation.
    internal static bool LooksLikeRaceWithExit(Exception exception)
    {
        return exception switch
        {
            InvalidOperationException => true,
            Win32Exception win32 => win32.NativeErrorCode == AccessDeniedErrorCode,
            AggregateException aggregate => aggregate.InnerExceptions.All(LooksLikeRaceWithExit),
            _ => false,
        };
    }
}
