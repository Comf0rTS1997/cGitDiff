using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Status;

/// <summary>Reads the status of a worktree.</summary>
public interface IStatusService
{
    /// <summary>Lists changes with untracked files shown as folders (UntrackedMode.Normal).</summary>
    Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Lists changes with an explicit untracked-file mode.</summary>
    Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, StatusUntrackedMode untracked, CancellationToken cancellationToken);
}
