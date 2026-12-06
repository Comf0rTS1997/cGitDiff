using System.Collections.Concurrent;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Git;

/// <summary>Caches git clients by repository common dir so all worktrees share one write queue.</summary>
public sealed class GitClientFactory : IGitClientFactory
{
    private const string UnscopedKey = "(no repository)";

    private readonly ConcurrentDictionary<string, GitClient> clients = new(StringComparer.OrdinalIgnoreCase);
    private readonly GitRunner runner;
    private readonly GitCommandLog log;

    public GitClientFactory(GitRunner runner, GitCommandLog log)
    {
        this.runner = runner;
        this.log = log;
    }

    public IGitClient Unscoped => ClientFor(UnscopedKey);

    public IGitClient For(RepoContext repo)
    {
        return ClientFor(Path.TrimEndingDirectorySeparator(Path.GetFullPath(repo.CommonDir)));
    }

    private GitClient ClientFor(string key)
    {
        return clients.GetOrAdd(key, static (k, state) => new GitClient(k, state.runner, state.log), (runner, log));
    }
}
