namespace cGitDiff.Core.Lfs;

/// <summary>The locks of a repository at one moment; Error is set when the server could not be asked.</summary>
public sealed class LfsLockSnapshot
{
    private readonly Dictionary<string, LfsLock> byPath;

    public LfsLockSnapshot(IReadOnlyList<LfsLock> locks, DateTimeOffset fetchedAt, string? error)
    {
        Locks = locks;
        FetchedAt = fetchedAt;
        Error = error;
        byPath = new Dictionary<string, LfsLock>(locks.Count, StringComparer.OrdinalIgnoreCase);

        foreach (LfsLock held in locks)
        {
            byPath[held.Path] = held;
        }
    }

    public IReadOnlyList<LfsLock> Locks { get; }

    public DateTimeOffset FetchedAt { get; }

    public string? Error { get; }

    public static LfsLockSnapshot Failed(string error, DateTimeOffset fetchedAt)
    {
        return new LfsLockSnapshot([], fetchedAt, error);
    }

    public LfsLock? Find(string path)
    {
        return byPath.GetValueOrDefault(path);
    }

    /// <summary>True when both snapshots hold the same locks and the same error, ignoring when they were fetched.</summary>
    public bool HasSameContent(LfsLockSnapshot? other)
    {
        return other is not null
            && string.Equals(Error, other.Error, StringComparison.Ordinal)
            && Locks.Count == other.Locks.Count
            && Locks.All(held => other.byPath.TryGetValue(held.Path, out LfsLock? match) && match == held);
    }
}
