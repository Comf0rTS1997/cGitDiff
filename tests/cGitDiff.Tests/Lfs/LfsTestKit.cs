using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Lfs;

/// <summary>A clock a test moves by hand.</summary>
internal sealed class LfsFakeClock : TimeProvider
{
    private DateTimeOffset now = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow()
    {
        return now;
    }

    public void Advance(TimeSpan by)
    {
        now += by;
    }
}

/// <summary>A lock source that returns what the test set and counts its calls.</summary>
internal sealed class LfsFakeLockReader : ILfsLockReader
{
    private readonly LfsFakeClock clock;
    private int calls;

    public LfsFakeLockReader(LfsFakeClock clock)
    {
        this.clock = clock;
    }

    public IReadOnlyList<LfsLock> Locks { get; set; } = [];

    public string? Error { get; set; }

    public TaskCompletionSource? Gate { get; set; }

    public int Calls => Volatile.Read(ref calls);

    public async Task<LfsLockSnapshot> ReadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref calls);

        if (Gate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        return Error is null ? new LfsLockSnapshot(Locks, clock.GetUtcNow(), null) : LfsLockSnapshot.Failed(Error, clock.GetUtcNow());
    }
}
