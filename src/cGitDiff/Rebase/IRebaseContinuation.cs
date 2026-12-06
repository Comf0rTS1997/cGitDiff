using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Rebase;

/// <summary>Continues or skips a stopped operation; a rebase started with -i keeps the app as its editors.</summary>
public interface IRebaseContinuation
{
    Task<MergeOperationOutcome> ContinueAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken);

    Task<MergeOperationOutcome> SkipAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken);
}
