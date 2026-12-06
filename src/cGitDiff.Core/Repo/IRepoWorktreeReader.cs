namespace cGitDiff.Core.Repo;

/// <summary>Lists the worktrees of a repository.</summary>
public interface IRepoWorktreeReader
{
    Task<IReadOnlyList<RepoWorktreeInfo>> ListAsync(RepoContext repo, CancellationToken cancellationToken);
}
