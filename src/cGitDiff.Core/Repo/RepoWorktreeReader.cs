using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>Reads `git worktree list --porcelain -z` and marks which folders still exist.</summary>
public sealed class RepoWorktreeReader : IRepoWorktreeReader
{
    private readonly IGitClientFactory clients;

    public RepoWorktreeReader(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<IReadOnlyList<RepoWorktreeInfo>> ListAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitResult result = await clients.For(repo).RunAsync(repo.ReadRequest("worktree", "list", "--porcelain", "-z"), cancellationToken).ConfigureAwait(false);
        IReadOnlyList<RepoWorktreeInfo> parsed = RepoWorktreeListParser.Parse(result.Stdout.Span);
        return parsed.Select(worktree => worktree with { FolderExists = Directory.Exists(worktree.Path) }).ToArray();
    }
}
