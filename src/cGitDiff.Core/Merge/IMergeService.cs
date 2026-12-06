using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Merge;

/// <summary>Merge, rebase, cherry-pick, revert and reset, plus continue, skip and abort for an unfinished one.</summary>
public interface IMergeService
{
    /// <summary>Merges a revision into the current branch; Squash leaves the result staged and uncommitted.</summary>
    Task<MergeOperationOutcome> MergeAsync(RepoContext repo, string rev, MergeMode mode, CancellationToken cancellationToken);

    Task<MergeOperationOutcome> RebaseAsync(RepoContext repo, string onto, CancellationToken cancellationToken);

    Task<MergeOperationOutcome> CherryPickAsync(RepoContext repo, GitObjectId commit, CancellationToken cancellationToken);

    Task<MergeOperationOutcome> RevertAsync(RepoContext repo, GitObjectId commit, CancellationToken cancellationToken);

    Task ResetAsync(RepoContext repo, string target, MergeResetMode mode, CancellationToken cancellationToken);

    Task<MergeOperationOutcome> ContinueAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken);

    Task<MergeOperationOutcome> SkipAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken);

    Task AbortAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken);
}
