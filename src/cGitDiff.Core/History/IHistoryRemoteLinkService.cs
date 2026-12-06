using cGitDiff.Core.Repo;

namespace cGitDiff.Core.History;

/// <summary>Finds the web address of the remote a repository publishes to, for the Open on remote action.</summary>
public interface IHistoryRemoteLinkService
{
    /// <summary>Reads the url of the preferred remote, else origin, else the first remote; null when no known host matches.</summary>
    Task<HistoryRemoteLink?> GetLinkAsync(RepoContext repo, string? preferredRemote, CancellationToken cancellationToken);
}
