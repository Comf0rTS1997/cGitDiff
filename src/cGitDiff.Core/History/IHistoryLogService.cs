using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.History;

/// <summary>Reads commit history; the commit store and lane layout live with the History feature, not here.</summary>
public interface IHistoryLogService
{
    /// <summary>Streams the log in batches so the first page can be shown while git is still running.</summary>
    IAsyncEnumerable<HistoryCommitBatch> StreamAsync(RepoContext repo, HistoryLogQuery query, CancellationToken cancellationToken);

    Task<HistoryCommitDetails> GetDetailsAsync(RepoContext repo, GitObjectId id, CancellationToken cancellationToken);

    /// <summary>Reads one commit header by any revision, or null when the revision does not resolve.</summary>
    Task<HistoryCommitHeader?> GetHeaderAsync(RepoContext repo, string rev, CancellationToken cancellationToken);

    /// <summary>Reads a page of the reflog of a ref such as HEAD, newest first.</summary>
    Task<IReadOnlyList<HistoryReflogEntry>> GetReflogAsync(RepoContext repo, string refName, int skip, int maxCount, CancellationToken cancellationToken);

    /// <summary>Resolves a revision to a commit id, or null when it does not exist.</summary>
    Task<GitObjectId?> ResolveAsync(RepoContext repo, string rev, CancellationToken cancellationToken);

    Task<bool> IsAncestorAsync(RepoContext repo, GitObjectId ancestor, GitObjectId descendant, CancellationToken cancellationToken);
}
