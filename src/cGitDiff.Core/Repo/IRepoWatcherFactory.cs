namespace cGitDiff.Core.Repo;

/// <summary>Creates a RepoWatcher for a worktree.</summary>
public interface IRepoWatcherFactory
{
    RepoWatcher Create(RepoContext repo);
}
