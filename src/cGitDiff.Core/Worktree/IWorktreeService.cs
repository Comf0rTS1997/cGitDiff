using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Worktree;

/// <summary>Adds, removes, locks, moves, prunes and repairs worktrees; listing them is IRepoWorktreeReader.</summary>
public interface IWorktreeService
{
    Task AddAsync(RepoContext repo, WorktreeAddRequest request, CancellationToken cancellationToken);

    /// <summary>Removes a linked worktree; force also removes a dirty one, but a locked one must be unlocked first so a lock taken in the meantime still protects it.</summary>
    Task RemoveAsync(RepoContext repo, string path, bool force, CancellationToken cancellationToken);

    Task LockAsync(RepoContext repo, string path, string? reason, CancellationToken cancellationToken);

    Task UnlockAsync(RepoContext repo, string path, CancellationToken cancellationToken);

    Task MoveAsync(RepoContext repo, string path, string newPath, CancellationToken cancellationToken);

    /// <summary>Prunes stale worktree records; a dry run only lists what would go.</summary>
    Task<IReadOnlyList<string>> PruneAsync(RepoContext repo, bool dryRun, CancellationToken cancellationToken);

    Task RepairAsync(RepoContext repo, CancellationToken cancellationToken);
}
