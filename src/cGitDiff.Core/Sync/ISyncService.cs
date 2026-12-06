using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Sync;

/// <summary>Fetch, pull and push with progress parsed from git's --progress output; a pull can be cancelled only while it fetches.</summary>
public interface ISyncService
{
    Task FetchAsync(RepoContext repo, SyncFetchRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken);

    /// <summary>Pulls; the outcome is Stopped when a merge or rebase hit conflicts, and only the fetch step can be cancelled, which throws SyncPullCancelledException.</summary>
    Task<MergeOperationOutcome> PullAsync(RepoContext repo, SyncPullRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken);

    Task PushAsync(RepoContext repo, SyncPushRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken);
}
