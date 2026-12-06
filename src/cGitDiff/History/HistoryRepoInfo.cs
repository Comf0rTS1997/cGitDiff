using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.History;

/// <summary>What History knows about the repository around its commits: the ref pills and the hosting link.</summary>
public sealed record HistoryRepoInfo(HistoryRefIndex Refs, HistoryRemoteLink? Remote);

/// <summary>Reads the refs, worktrees and remote of a repository in parallel and turns them into a HistoryRepoInfo.</summary>
public sealed class HistoryRepoInfoLoader
{
    private readonly IRepoRefService refService;
    private readonly IRepoWorktreeReader worktrees;
    private readonly IHistoryRemoteLinkService remoteLinks;

    public HistoryRepoInfoLoader(IRepoRefService refService, IRepoWorktreeReader worktrees, IHistoryRemoteLinkService remoteLinks)
    {
        this.refService = refService;
        this.worktrees = worktrees;
        this.remoteLinks = remoteLinks;
    }

    public async Task<HistoryRepoInfo> LoadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Task<RepoRefs> refsTask = refService.GetRefsAsync(repo, cancellationToken);
        Task<IReadOnlyList<RepoWorktreeInfo>> worktreesTask = worktrees.ListAsync(repo, cancellationToken);
        RepoRefs refs = await refsTask;
        IReadOnlyList<RepoWorktreeInfo> others = await worktreesTask;
        HistoryRemoteLink? link = await remoteLinks.GetLinkAsync(repo, RemoteOfCurrentBranch(refs), cancellationToken);
        return new HistoryRepoInfo(HistoryRefIndex.Build(refs, others, repo), link);
    }

    private static string? RemoteOfCurrentBranch(RepoRefs refs)
    {
        string? upstream = refs.Branches.FirstOrDefault(branch => branch.IsCurrent)?.Upstream;
        int slash = upstream?.IndexOf('/') ?? -1;
        return upstream is not null && slash > 0 ? upstream[..slash] : null;
    }
}
