using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Lfs;

/// <summary>An LFS service whose answers a test sets and whose calls it can read back.</summary>
public sealed class FakeLfsService : ILfsService
{
    public event EventHandler<LfsLocksChangedEventArgs>? LocksChanged;

    public LfsStatus Status { get; set; } = new(true, "3.7.1", true, [], null);

    public List<LfsPattern> Patterns { get; } = [];

    public List<LfsLock> Locks { get; } = [];

    public string? LocksError { get; set; }

    public List<string> Calls { get; } = [];

    public Task<LfsStatus> GetStatusAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Task.FromResult(Status);
    }

    public Task<IReadOnlyList<LfsPattern>> GetPatternsAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<LfsPattern>>([.. Patterns]);
    }

    public Task TrackAsync(RepoContext repo, string pattern, CancellationToken cancellationToken)
    {
        Calls.Add($"track {pattern}");
        Patterns.Add(new LfsPattern(pattern, ".gitattributes", false));
        return Task.CompletedTask;
    }

    public Task UntrackAsync(RepoContext repo, LfsPattern pattern, CancellationToken cancellationToken)
    {
        Calls.Add($"untrack {pattern.Pattern} in {pattern.Source}");
        Patterns.Remove(pattern);
        return Task.CompletedTask;
    }

    public LfsLockSnapshot? PeekLocks(RepoContext repo)
    {
        return new LfsLockSnapshot([.. Locks], DateTimeOffset.UnixEpoch, LocksError);
    }

    public Task<LfsLockSnapshot> GetLocksAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Calls.Add("locks");
        return Task.FromResult(PeekLocks(repo)!);
    }

    public void InvalidateLocks(RepoContext repo)
    {
        Calls.Add("invalidate");
    }

    public Task LockAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        Calls.Add($"lock {path}");
        Locks.Add(new LfsLock("1", path, "me", true, null));
        return Task.CompletedTask;
    }

    public Task UnlockAsync(RepoContext repo, string path, bool force, CancellationToken cancellationToken)
    {
        Calls.Add(force ? $"force-unlock {path}" : $"unlock {path}");
        Locks.RemoveAll(held => held.Path == path);
        return Task.CompletedTask;
    }

    public void RaiseLocksChanged(RepoContext repo)
    {
        LocksChanged?.Invoke(this, new LfsLocksChangedEventArgs(repo));
    }
}

/// <summary>A mark lookup that knows exactly the paths a test put in it.</summary>
public sealed class FakeLfsLookup : ILfsMarkLookup
{
    public Dictionary<string, LfsMark?> Known { get; } = new(StringComparer.Ordinal);

    public bool TryGetKnown(RepoContext repo, string path, out LfsMark? mark)
    {
        mark = null;
        return Known.TryGetValue(path, out mark);
    }
}
