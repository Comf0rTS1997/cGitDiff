using System.Collections.Concurrent;
using System.IO;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Welcome;

/// <summary>Counts the worktrees of a repository with one `git worktree list`, remembering the answers for the session.</summary>
public sealed class WelcomeWorktreeCounter
{
    private readonly IGitClientFactory clients;
    private readonly ConcurrentDictionary<string, int> known = new(StringComparer.OrdinalIgnoreCase);

    public WelcomeWorktreeCounter(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    /// <summary>The number of worktrees, or null for a folder that is gone or that git cannot read; it never throws for those.</summary>
    public async Task<int?> CountAsync(string repositoryPath)
    {
        if (known.TryGetValue(repositoryPath, out var count))
        {
            return count;
        }

        var counted = await Task.Run(() => ReadAsync(repositoryPath));
        if (counted is { } value)
        {
            known[repositoryPath] = value;
        }

        return counted;
    }

    private async Task<int?> ReadAsync(string repositoryPath)
    {
        if (!Directory.Exists(repositoryPath))
        {
            return null;
        }

        try
        {
            var result = await clients.Unscoped.RunAsync(GitRequest.Read(repositoryPath, "worktree", "list", "--porcelain", "-z"), CancellationToken.None);
            return RepoWorktreeListParser.Parse(result.Stdout.Span).Count(worktree => !worktree.IsPrunable);
        }
        catch (GitError)
        {
            return null;
        }
    }
}
