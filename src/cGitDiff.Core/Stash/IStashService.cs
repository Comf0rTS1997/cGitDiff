using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Stash;

/// <summary>Lists, creates, applies and removes stashes; apply and pop name a stash by its id, since an index shifts whenever any stash is made or dropped.</summary>
public interface IStashService
{
    Task<IReadOnlyList<StashEntry>> ListAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Stashes changes; returns false when there was nothing to stash.</summary>
    Task<bool> PushAsync(RepoContext repo, StashPushRequest request, CancellationToken cancellationToken);

    /// <summary>Applies the stash with this id and keeps it; Stopped means conflicts, and a GitError says the stash is gone or git refused --index (see StashApplyFailure).</summary>
    Task<MergeOperationOutcome> ApplyAsync(RepoContext repo, GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken);

    /// <summary>Applies the stash with this id and drops it unless it conflicted; a GitError says the stash is gone or git refused --index (see StashApplyFailure).</summary>
    Task<MergeOperationOutcome> PopAsync(RepoContext repo, GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken);

    /// <summary>Drops the stash at this index; the index is only valid until the next stash is made or dropped.</summary>
    Task DropAsync(RepoContext repo, int index, CancellationToken cancellationToken);

    Task BranchAsync(RepoContext repo, int index, string branchName, CancellationToken cancellationToken);

    Task<IReadOnlyList<DiffFileChange>> GetFilesAsync(RepoContext repo, int index, CancellationToken cancellationToken);

    /// <summary>Drops the stash with this id; throws a GitError when it is no longer in the stash list.</summary>
    async Task DropAsync(RepoContext repo, GitObjectId stash, CancellationToken cancellationToken)
    {
        int index = await StashById.RequireIndexAsync(this, repo, stash, cancellationToken).ConfigureAwait(false);
        await DropAsync(repo, index, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates a branch from the stash with this id and drops the stash; throws a GitError when it is no longer in the stash list.</summary>
    async Task BranchAsync(RepoContext repo, GitObjectId stash, string branchName, CancellationToken cancellationToken)
    {
        int index = await StashById.RequireIndexAsync(this, repo, stash, cancellationToken).ConfigureAwait(false);
        await BranchAsync(repo, index, branchName, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lists the files of the stash with this id; throws a GitError when it is no longer in the stash list.</summary>
    async Task<IReadOnlyList<DiffFileChange>> GetFilesAsync(RepoContext repo, GitObjectId stash, CancellationToken cancellationToken)
    {
        int index = await StashById.RequireIndexAsync(this, repo, stash, cancellationToken).ConfigureAwait(false);
        return await GetFilesAsync(repo, index, cancellationToken).ConfigureAwait(false);
    }
}
