namespace cGitDiff.Core.Repo;

/// <summary>Creates watchers with the default debounce.</summary>
public sealed class RepoWatcherFactory : IRepoWatcherFactory
{
    public RepoWatcher Create(RepoContext repo)
    {
        return new RepoWatcher(repo, RepoWatcher.DefaultDebounce);
    }
}
