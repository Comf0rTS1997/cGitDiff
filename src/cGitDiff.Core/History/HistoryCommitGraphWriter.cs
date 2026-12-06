using System.Collections.Concurrent;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.History;

/// <summary>Writes a split commit-graph once per repository and session, because `log --topo-order` walks all history first without one.</summary>
public sealed class HistoryCommitGraphWriter : IHistoryCommitGraphWriter
{
    private const string ObjectsFolder = "objects";
    private const string InfoFolder = "info";
    private const string GraphFile = "commit-graph";
    private const string GraphChainFolder = "commit-graphs";

    private readonly IGitClientFactory clients;
    private readonly ConcurrentDictionary<string, bool> attempted = new(StringComparer.OrdinalIgnoreCase);

    public HistoryCommitGraphWriter(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<bool> EnsureAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (HasGraph(repo) || !attempted.TryAdd(repo.CommonDir, true))
        {
            return false;
        }

        // It queues behind other writes of the repository, and it is never cancelled: a killed git leaves its lock file behind.
        GitRequest request = repo.WriteRequest("commit-graph", "write", "--reachable", "--split");

        try
        {
            await clients.For(repo).RunAsync(request, CancellationToken.None).ConfigureAwait(false);
            return true;
        }
        catch (GitError)
        {
            // Only a speed-up: the failed command and its stderr are in the git log drawer.
            return false;
        }
    }

    private static bool HasGraph(RepoContext repo)
    {
        string info = Path.Combine(repo.CommonDir, ObjectsFolder, InfoFolder);
        return File.Exists(Path.Combine(info, GraphFile)) || Directory.Exists(Path.Combine(info, GraphChainFolder));
    }
}
