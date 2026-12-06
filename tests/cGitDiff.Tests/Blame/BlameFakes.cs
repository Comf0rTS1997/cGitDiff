using System.Runtime.CompilerServices;
using System.Text;
using cGitDiff.Core.Blame;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Diff;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Blame;

/// <summary>The first blame stream waits for a gate and ignores its token, like a batch git had already delivered when the load was superseded.</summary>
internal sealed class GatedBlameService : IBlameService
{
    private int streams;

    public static BlameCommit StaleCommit { get; } = Commit('1', "stale");

    public static BlameCommit FreshCommit { get; } = Commit('2', "fresh");

    public TaskCompletionSource FirstStreamStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource FirstStreamGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<BlameText> ReadTextAsync(RepoContext repo, string? revision, string path, CancellationToken cancellationToken)
    {
        return Task.FromResult(BlameText.FromBytes(Encoding.UTF8.GetBytes("a\nb\n"), null));
    }

    public Task<IReadOnlyList<string>> ListFilesAsync(RepoContext repo, string? revision, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<string>>(["f.txt"]);
    }

    public async IAsyncEnumerable<BlameBatch> StreamAsync(RepoContext repo, BlameRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        bool isFirst = Interlocked.Increment(ref streams) == 1;

        if (isFirst)
        {
            FirstStreamStarted.SetResult();
            await FirstStreamGate.Task;
        }

        BlameCommit commit = isFirst ? StaleCommit : FreshCommit;
        yield return new BlameBatch([new BlameChunk(commit, 1, 1, 2, "f.txt", null, null)], true);
    }

    private static BlameCommit Commit(char digit, string summary)
    {
        return new BlameCommit(GitObjectId.Parse(new string(digit, 40)), "A", "a@e.com", 1, summary, false);
    }
}

/// <summary>A log service whose details read fails the way a log with signatures printed in it does.</summary>
internal sealed class FailingDetailsLogService : IHistoryLogService
{
    public IAsyncEnumerable<HistoryCommitBatch> StreamAsync(RepoContext repo, HistoryLogQuery query, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public Task<HistoryCommitDetails> GetDetailsAsync(RepoContext repo, GitObjectId id, CancellationToken cancellationToken)
    {
        throw new InvalidDataException("The commit record could not be read.");
    }

    public Task<HistoryCommitHeader?> GetHeaderAsync(RepoContext repo, string rev, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public Task<IReadOnlyList<HistoryReflogEntry>> GetReflogAsync(RepoContext repo, string refName, int skip, int maxCount, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public Task<GitObjectId?> ResolveAsync(RepoContext repo, string rev, CancellationToken cancellationToken)
    {
        return Task.FromResult<GitObjectId?>(null);
    }

    public Task<bool> IsAncestorAsync(RepoContext repo, GitObjectId ancestor, GitObjectId descendant, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }
}

/// <summary>A diff service that cannot read the file, as for a directory that stands in for a submodule.</summary>
internal sealed class UnreadableDiffService : IDiffService
{
    public Task<IReadOnlyList<DiffFileChange>> GetChangesAsync(RepoContext repo, DiffTarget target, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<DiffFileChange>>([]);
    }

    public Task<DiffFile> GetFileDiffAsync(RepoContext repo, DiffTarget target, string path, DiffOptions options, CancellationToken cancellationToken)
    {
        throw new UnauthorizedAccessException($"Access to the path '{path}' is denied.");
    }

    public Task<byte[]> GetBlobAsync(RepoContext repo, string rev, string path, CancellationToken cancellationToken)
    {
        throw new UnauthorizedAccessException($"Access to the path '{path}' is denied.");
    }
}

/// <summary>The first commit stream of the first side waits for a gate and ignores its token, so its batch arrives after a newer comparison started.</summary>
internal sealed class GatedCompareService : ICompareService
{
    private int leftStreams;

    public static GitObjectId StaleId { get; } = GitObjectId.Parse(new string('1', 40));

    public static GitObjectId FreshId { get; } = GitObjectId.Parse(new string('2', 40));

    public TaskCompletionSource FirstLeftStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource FirstLeftGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<CompareSummary> GetSummaryAsync(RepoContext repo, CompareSpec spec, CancellationToken cancellationToken)
    {
        return Task.FromResult(new CompareSummary(GitObjectId.Parse(new string('a', 40)), GitObjectId.Parse(new string('b', 40)), null, 1, 0));
    }

    public async IAsyncEnumerable<HistoryCommitBatch> StreamSideAsync(RepoContext repo, CompareSummary summary, CompareSide side, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (side == CompareSide.RightOnly)
        {
            yield return new HistoryCommitBatch([], true);
            yield break;
        }

        bool isFirst = Interlocked.Increment(ref leftStreams) == 1;

        if (isFirst)
        {
            FirstLeftStarted.SetResult();
            await FirstLeftGate.Task;
        }

        yield return new HistoryCommitBatch([Header(isFirst ? StaleId : FreshId)], true);
    }

    public Task<IReadOnlyList<CompareFile>> GetFilesAsync(RepoContext repo, CompareSummary summary, bool threeDot, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<CompareFile>>([]);
    }

    private static HistoryCommitHeader Header(GitObjectId id)
    {
        return new HistoryCommitHeader(id, [], "A", "a@e.com", "A", "a@e.com", 1, 1, "subject");
    }
}
