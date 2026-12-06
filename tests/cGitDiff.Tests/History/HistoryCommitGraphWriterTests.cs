using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.History;

public sealed class HistoryCommitGraphWriterTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task A_repository_without_a_commit_graph_gets_one_once()
    {
        repo.ImportGeneratedHistory(300);
        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        var writer = new HistoryCommitGraphWriter(repo.Context.Clients);
        string chain = Path.Combine(context.CommonDir, "objects", "info", "commit-graphs", "commit-graph-chain");
        Assert.False(File.Exists(chain));

        bool first = await writer.EnsureAsync(context, CancellationToken.None);
        bool second = await writer.EnsureAsync(context, CancellationToken.None);

        Assert.True(first);
        Assert.False(second);
        Assert.True(File.Exists(chain));
        Assert.Equal(0, repo.TryGit("commit-graph", "verify").ExitCode);
    }

    [Fact]
    public async Task The_commit_graph_is_written_through_the_write_queue()
    {
        repo.ImportGeneratedHistory(100);
        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        var writer = new HistoryCommitGraphWriter(repo.Context.Clients);

        await writer.EnsureAsync(context, CancellationToken.None);

        GitCommandLogEntry entry = repo.Context.Log.Entries.Last(candidate => candidate.Args.Contains("commit-graph") && candidate.WorkingDirectory == context.WorktreeRoot);
        Assert.Equal(GitAccess.Write, entry.Access);
    }

    [Fact]
    public async Task A_repository_that_has_a_commit_graph_is_left_alone()
    {
        repo.ImportGeneratedHistory(50);
        repo.Git("commit-graph", "write", "--reachable");
        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        var writer = new HistoryCommitGraphWriter(repo.Context.Clients);

        Assert.False(await writer.EnsureAsync(context, CancellationToken.None));
        Assert.False(Directory.Exists(Path.Combine(context.CommonDir, "objects", "info", "commit-graphs")));
    }

    [Fact]
    public async Task A_cancelled_request_does_not_start_git()
    {
        repo.ImportGeneratedHistory(50);
        RepoContext context = await repo.Context.OpenAsync(repo.Path);
        var writer = new HistoryCommitGraphWriter(repo.Context.Clients);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => writer.EnsureAsync(context, cancelled.Token));
    }
}
