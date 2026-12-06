using cGitDiff.Core.Repo;

namespace cGitDiff.Core.RepoSettings;

/// <summary>Adds, edits, renames, prunes and removes the remotes of a repository.</summary>
public interface IRepoSettingsRemoteService
{
    /// <summary>The remotes with the number of their remote-tracking branches, sorted by name.</summary>
    Task<IReadOnlyList<RepoSettingsRemoteInfo>> ListAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>The local branches that use the remote as their upstream remote.</summary>
    Task<IReadOnlyList<string>> GetTrackingBranchesAsync(RepoContext repo, string remote, CancellationToken cancellationToken);

    Task AddAsync(RepoContext repo, string name, string url, CancellationToken cancellationToken);

    Task SetUrlAsync(RepoContext repo, string name, string url, CancellationToken cancellationToken);

    /// <summary>Renames the remote; git moves its tracking branches and their config along.</summary>
    Task RenameAsync(RepoContext repo, string name, string newName, CancellationToken cancellationToken);

    /// <summary>Lists the remote-tracking branches a prune would delete; this asks the server.</summary>
    Task<IReadOnlyList<string>> PreviewPruneAsync(RepoContext repo, string name, CancellationToken cancellationToken);

    Task PruneAsync(RepoContext repo, string name, CancellationToken cancellationToken);

    /// <summary>Removes the remote, its remote-tracking branches and the upstream setting of the branches that used it.</summary>
    Task RemoveAsync(RepoContext repo, string name, CancellationToken cancellationToken);
}
