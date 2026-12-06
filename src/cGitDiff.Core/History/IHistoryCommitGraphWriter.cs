using cGitDiff.Core.Repo;

namespace cGitDiff.Core.History;

/// <summary>Writes the commit-graph file git needs to produce the first page of a long history quickly.</summary>
public interface IHistoryCommitGraphWriter
{
    /// <summary>Writes a split commit-graph when the repository has none; true when it wrote one, false when one exists or the write failed.</summary>
    Task<bool> EnsureAsync(RepoContext repo, CancellationToken cancellationToken);
}
