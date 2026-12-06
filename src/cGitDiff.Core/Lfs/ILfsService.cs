using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Reads Git LFS state and runs its track, untrack, lock and unlock commands.</summary>
public interface ILfsService
{
    /// <summary>Raised after the cached lock list of a repository changed, on a background thread.</summary>
    event EventHandler<LfsLocksChangedEventArgs>? LocksChanged;

    Task<LfsStatus> GetStatusAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>The tracked patterns of every .gitattributes file in the worktree.</summary>
    Task<IReadOnlyList<LfsPattern>> GetPatternsAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Adds the pattern to .gitattributes at the worktree root.</summary>
    Task TrackAsync(RepoContext repo, string pattern, CancellationToken cancellationToken);

    /// <summary>Removes the pattern from the .gitattributes file it came from.</summary>
    Task UntrackAsync(RepoContext repo, LfsPattern pattern, CancellationToken cancellationToken);

    /// <summary>The cached locks, or null before the first fetch; never contacts the server.</summary>
    LfsLockSnapshot? PeekLocks(RepoContext repo);

    /// <summary>Asks the server now and refreshes the cache; a failure is carried in the snapshot's Error.</summary>
    Task<LfsLockSnapshot> GetLocksAsync(RepoContext repo, CancellationToken cancellationToken);

    /// <summary>Marks the cached locks stale so the next mark request fetches them again.</summary>
    void InvalidateLocks(RepoContext repo);

    Task LockAsync(RepoContext repo, string path, CancellationToken cancellationToken);

    /// <summary>Releases the lock; force removes a lock held by someone else.</summary>
    Task UnlockAsync(RepoContext repo, string path, bool force, CancellationToken cancellationToken);
}
