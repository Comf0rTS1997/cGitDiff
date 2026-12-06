namespace cGitDiff.Core.Repo;

/// <summary>Reads all branches, remote branches, tags and HEAD of a repository in one git call.</summary>
public interface IRepoRefService
{
    Task<RepoRefs> GetRefsAsync(RepoContext repo, CancellationToken cancellationToken);
}
