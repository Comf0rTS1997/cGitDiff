using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Branch;

/// <summary>Creates, switches, renames, deletes and re-tracks branches; pushing any branch goes through ISyncService.</summary>
public interface IBranchService
{
    Task CreateAsync(RepoContext repo, string name, string startPoint, BranchTrackMode trackMode, bool checkout, CancellationToken cancellationToken);

    Task CheckoutAsync(RepoContext repo, string name, CancellationToken cancellationToken);

    Task CheckoutDetachedAsync(RepoContext repo, string rev, CancellationToken cancellationToken);

    /// <summary>Creates a local branch from a remote branch such as origin/feature, sets it to track, and checks it out.</summary>
    Task CheckoutAndTrackAsync(RepoContext repo, string remoteBranch, string localName, CancellationToken cancellationToken);

    Task RenameAsync(RepoContext repo, string oldName, string newName, CancellationToken cancellationToken);

    /// <summary>Deletes a local branch; force uses -D and discards unmerged work.</summary>
    Task DeleteAsync(RepoContext repo, string name, bool force, CancellationToken cancellationToken);

    Task DeleteRemoteAsync(RepoContext repo, string remote, string branch, CancellationToken cancellationToken);

    Task SetUpstreamAsync(RepoContext repo, string branch, string upstream, CancellationToken cancellationToken);

    Task UnsetUpstreamAsync(RepoContext repo, string branch, CancellationToken cancellationToken);

    Task<bool> IsMergedAsync(RepoContext repo, string branch, string into, CancellationToken cancellationToken);
}
