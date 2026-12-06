namespace cGitDiff.Tests.History;

public sealed class HistoryCommitGraphFilesTests
{
    private const int LockedForAttempts = 3;
    private const int AttemptsAcrossTheLock = 12;
    private static readonly TimeSpan ShortDelay = TimeSpan.FromMilliseconds(20);
    private static readonly TimeSpan LockTime = TimeSpan.FromMilliseconds(150);

    private static string FolderWithGraph()
    {
        string folder = TempDirectory.Create("history-graphfiles");
        File.WriteAllText(Path.Combine(folder, "commit-graph"), "graph");
        Directory.CreateDirectory(Path.Combine(folder, "commit-graphs"));
        File.WriteAllText(Path.Combine(folder, "commit-graphs", "graph-chain"), "chain");
        return folder;
    }

    [Fact]
    public async Task A_missing_graph_is_not_an_error()
    {
        string folder = TempDirectory.Create("history-graphfiles");

        try
        {
            await HistoryCommitGraphFiles.RemoveAsync(folder);

            Assert.Empty(Directory.GetFileSystemEntries(folder));
        }
        finally
        {
            TempDirectory.Delete(folder);
        }
    }

    [Fact]
    public async Task A_graph_file_that_is_locked_for_a_moment_is_removed_once_the_lock_ends()
    {
        string folder = FolderWithGraph();

        try
        {
            string graph = Path.Combine(folder, "commit-graph");
            await using var held = new FileStream(graph, FileMode.Open, FileAccess.Read, FileShare.None);
            Task release = Task.Delay(LockTime).ContinueWith(_ => held.Dispose(), TaskScheduler.Default);

            await HistoryCommitGraphFiles.RemoveAsync(folder, AttemptsAcrossTheLock, ShortDelay);
            await release;

            Assert.False(File.Exists(graph));
            Assert.False(Directory.Exists(Path.Combine(folder, "commit-graphs")));
        }
        finally
        {
            TempDirectory.Delete(folder);
        }
    }

    [Fact]
    public async Task A_graph_file_that_stays_locked_fails_loud_after_the_attempts()
    {
        string folder = FolderWithGraph();

        try
        {
            await using var held = new FileStream(Path.Combine(folder, "commit-graph"), FileMode.Open, FileAccess.Read, FileShare.None);

            Exception? error = await Record.ExceptionAsync(() => HistoryCommitGraphFiles.RemoveAsync(folder, LockedForAttempts, ShortDelay));

            Assert.True(error is IOException or UnauthorizedAccessException, $"Expected a lock error, got {error?.GetType().Name ?? "none"}.");
        }
        finally
        {
            TempDirectory.Delete(folder);
        }
    }
}
