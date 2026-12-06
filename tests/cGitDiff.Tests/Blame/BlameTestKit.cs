using cGitDiff.Core.Blame;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Diff;
using cGitDiff.Core.FileHistory;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Tests.Diff;

namespace cGitDiff.Tests.Blame;

/// <summary>Builds the blame, file history and compare services over real git, with the isolated test configuration.</summary>
internal sealed class BlameTestKit
{
    private BlameTestKit(GitTestContext context)
    {
        Context = context;
        Diffs = DiffTestKit.CreateService(context);
        Logs = new HistoryLogService(context.Clients, new HistoryDetailsReader(context.Clients, Diffs), new HistoryReflogReader(context.Clients));
        Blame = new BlameService(context.Clients, Logs, Diffs);
        FileHistory = new FileHistoryService(context.Clients, Logs);
        Compare = new CompareService(context.Clients, Logs, Diffs, new StatusService(context.Clients));
    }

    public GitTestContext Context { get; }

    public DiffService Diffs { get; }

    public HistoryLogService Logs { get; }

    public BlameService Blame { get; }

    public FileHistoryService FileHistory { get; }

    public CompareService Compare { get; }

    public static BlameTestKit Create()
    {
        return new BlameTestKit(GitTestContext.Shared);
    }

    public Task<RepoContext> OpenAsync(TempRepo repo)
    {
        return Context.OpenAsync(repo.Path);
    }

    public async Task<List<BlameChunk>> BlameAsync(TempRepo repo, string path, string? revision, BlameOptions options)
    {
        RepoContext context = await OpenAsync(repo);
        var chunks = new List<BlameChunk>();

        await foreach (BlameBatch batch in Blame.StreamAsync(context, new BlameRequest(path, revision, options), CancellationToken.None))
        {
            chunks.AddRange(batch.Chunks);
        }

        return chunks;
    }

    public async Task<List<FileHistoryEntry>> HistoryAsync(TempRepo repo, string path, string? revision)
    {
        RepoContext context = await OpenAsync(repo);
        var entries = new List<FileHistoryEntry>();

        await foreach (FileHistoryBatch batch in FileHistory.StreamAsync(context, path, revision, CancellationToken.None))
        {
            entries.AddRange(batch.Entries);
        }

        return entries;
    }

    public async Task<List<HistoryCommitHeader>> SideAsync(RepoContext repo, CompareSummary summary, CompareSide side)
    {
        var commits = new List<HistoryCommitHeader>();

        await foreach (HistoryCommitBatch batch in Compare.StreamSideAsync(repo, summary, side, CancellationToken.None))
        {
            commits.AddRange(batch.Commits);
        }

        return commits;
    }
}
