using System.Diagnostics;

namespace cGitDiff.Tests.Blame;

/// <summary>Waits for work a view model starts and does not return, such as a diff load or a reload after an option changed.</summary>
internal static class BlameWait
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(10);

    public static async Task UntilAsync(Func<bool> condition)
    {
        long start = Stopwatch.GetTimestamp();

        while (!condition())
        {
            if (Stopwatch.GetElapsedTime(start) > Timeout)
            {
                throw new TimeoutException("The condition did not become true in time.");
            }

            await Task.Delay(PollInterval);
        }
    }
}
