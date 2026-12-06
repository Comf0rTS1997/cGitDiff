using cGitDiff.Core.Diff;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.History;

/// <summary>A real HistoryLogService over real git, with a fake diff service for the file list.</summary>
public sealed class HistoryServiceHarness
{
    private HistoryServiceHarness(GitTestContext context, FakeHistoryDiffService diffs)
    {
        Diffs = diffs;
        Service = new HistoryLogService(context.Clients, new HistoryDetailsReader(context.Clients, diffs), new HistoryReflogReader(context.Clients));
    }

    public HistoryLogService Service { get; }

    public FakeHistoryDiffService Diffs { get; }

    public static HistoryServiceHarness Create(GitTestContext context)
    {
        return new HistoryServiceHarness(context, new FakeHistoryDiffService());
    }

    public async Task<List<HistoryCommitBatch>> StreamAsync(RepoContext repo, HistoryLogQuery query)
    {
        var batches = new List<HistoryCommitBatch>();

        await foreach (HistoryCommitBatch batch in Service.StreamAsync(repo, query, CancellationToken.None))
        {
            batches.Add(batch);
        }

        return batches;
    }

    public async Task<List<HistoryCommitHeader>> StreamAllAsync(RepoContext repo, HistoryLogQuery query)
    {
        List<HistoryCommitBatch> batches = await StreamAsync(repo, query);
        return batches.SelectMany(batch => batch.Commits).ToList();
    }
}

/// <summary>Returns a fixed file list for any commit target and records what was asked.</summary>
public sealed class FakeHistoryDiffService : IDiffService
{
    public List<DiffFileChange> Changes { get; } = [];

    public List<DiffTarget> Requested { get; } = [];

    public Task<IReadOnlyList<DiffFileChange>> GetChangesAsync(RepoContext repo, DiffTarget target, CancellationToken cancellationToken)
    {
        Requested.Add(target);
        return Task.FromResult<IReadOnlyList<DiffFileChange>>(Changes.ToList());
    }

    public List<(DiffTarget Target, string Path)> FileDiffRequests { get; } = [];

    public Task<DiffFile> GetFileDiffAsync(RepoContext repo, DiffTarget target, string path, DiffOptions options, CancellationToken cancellationToken)
    {
        FileDiffRequests.Add((target, path));
        return Task.FromResult(new DiffFile(path, null, DiffFileChangeStatus.Modified, null, null, false, false, false, false, null, null, string.Empty, []));
    }

    public Task<byte[]> GetBlobAsync(RepoContext repo, string rev, string path, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }
}
