namespace cGitDiff.Tests.Pickers;

/// <summary>Waits for work a command started without returning its task, with a limit so a failure cannot hang a run.</summary>
public static class PickerWait
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(10);

    public static async Task UntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Limit;
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(Step);
        }

        Assert.True(condition(), "The expected work did not happen in time.");
    }
}
