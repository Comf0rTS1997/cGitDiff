namespace cGitDiff.Tests.History;

/// <summary>Removes the commit-graph files of a test clone, retrying while another process still holds them.</summary>
public static class HistoryCommitGraphFiles
{
    private const int DefaultAttempts = 8;
    private const int DelayGrowth = 2;
    private const string GraphFile = "commit-graph";
    private const string GraphChain = "commit-graphs";
    private static readonly TimeSpan DefaultFirstDelay = TimeSpan.FromMilliseconds(50);

    public static Task RemoveAsync(string objectsInfoFolder)
    {
        return RemoveAsync(objectsInfoFolder, DefaultAttempts, DefaultFirstDelay);
    }

    /// <summary>Tries a bounded number of times with growing pauses, then lets the last lock error through.</summary>
    public static async Task RemoveAsync(string objectsInfoFolder, int attempts, TimeSpan firstDelay)
    {
        TimeSpan delay = firstDelay;

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                RemoveOnce(objectsInfoFolder);
                return;
            }
            catch (Exception exception) when ((exception is IOException or UnauthorizedAccessException) && attempt < attempts)
            {
                await Task.Delay(delay);
                delay *= DelayGrowth;
            }
        }
    }

    private static void RemoveOnce(string objectsInfoFolder)
    {
        File.Delete(Path.Combine(objectsInfoFolder, GraphFile));
        string chain = Path.Combine(objectsInfoFolder, GraphChain);

        if (Directory.Exists(chain))
        {
            Directory.Delete(chain, true);
        }
    }
}
