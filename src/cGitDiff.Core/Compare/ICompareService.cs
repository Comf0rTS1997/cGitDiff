using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Compare;

/// <summary>Reads what separates two revisions, or a revision and the files on disk.</summary>
public interface ICompareService
{
    /// <summary>Resolves both sides and counts the commits only one side has; throws RevisionNotFoundException for a side that does not resolve.</summary>
    Task<CompareSummary> GetSummaryAsync(RepoContext repo, CompareSpec spec, CancellationToken cancellationToken);

    /// <summary>Streams the commits only one side has, newest first; a comparison with the working tree has none.</summary>
    IAsyncEnumerable<HistoryCommitBatch> StreamSideAsync(RepoContext repo, CompareSummary summary, CompareSide side, CancellationToken cancellationToken);

    /// <summary>Lists the changed files under the chosen dots; against the working tree it also lists untracked files.</summary>
    Task<IReadOnlyList<CompareFile>> GetFilesAsync(RepoContext repo, CompareSummary summary, bool threeDot, CancellationToken cancellationToken);
}
