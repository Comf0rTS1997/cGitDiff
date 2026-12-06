using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Bisect;

/// <summary>Starts, steers and ends a bisect with git bisect; the state it returns is read back from the repository.</summary>
public interface IBisectService
{
    /// <summary>The bisect the worktree is in, or null when it is not bisecting.</summary>
    Task<BisectState?> ReadAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Plans a bisect between two commits on one line of history, the older being good; throws a GitError when it cannot.</summary>
    Task<BisectPlan> PlanBetweenAsync(RepoContext repo, GitObjectId first, GitObjectId second, CancellationToken cancellationToken);

    /// <summary>Plans a bisect from a good commit to a bad descendant; throws a GitError when it cannot.</summary>
    Task<BisectPlan> PlanAsync(RepoContext repo, GitObjectId good, GitObjectId bad, CancellationToken cancellationToken);

    /// <summary>Stashes local changes, then starts bisecting; the first commit to test is checked out.</summary>
    Task<BisectState> StartAsync(RepoContext repo, GitObjectId good, GitObjectId bad, CancellationToken cancellationToken);

    /// <summary>Marks a commit still in range; a null rev means the checked-out one.</summary>
    Task<BisectState> MarkAsync(RepoContext repo, BisectVerdict verdict, GitObjectId? rev, CancellationToken cancellationToken);

    /// <summary>Resets the bisect, goes back to where it started and puts the stashed changes back.</summary>
    Task<BisectEndResult> EndAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Puts the changes stashed at the start back after the bisect ended outside the app; does nothing while a bisect is running.</summary>
    Task<BisectStashRestore> RestoreStashAsync(RepoContext repo, CancellationToken cancellationToken);
}
