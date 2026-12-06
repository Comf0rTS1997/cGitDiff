namespace cGitDiff.Core.Status;

/// <summary>Counts the changes of a worktree by its path, for badges of worktrees other than the focused one.</summary>
public interface IStatusWorktreeCounter
{
    /// <summary>Runs one status over the worktree folder; untracked files are counted as folders, which keeps it cheap.</summary>
    Task<StatusCounts> CountAsync(string worktreePath, CancellationToken cancellationToken);
}
