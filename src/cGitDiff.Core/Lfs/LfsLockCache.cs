using System.Collections.Concurrent;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Keeps the last lock list of each repository so marks never wait for the server; stale data is refreshed in the background.</summary>
internal sealed class LfsLockCache : IDisposable
{
    public static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(60);

    private readonly ILfsLockReader reader;
    private readonly TimeProvider time;
    private readonly ConcurrentDictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource shutdown = new();

    public LfsLockCache(ILfsLockReader reader, TimeProvider time)
    {
        this.reader = reader;
        this.time = time;
    }

    public event EventHandler<LfsLocksChangedEventArgs>? Changed;

    public LfsLockSnapshot? Peek(RepoContext repo)
    {
        return entries.TryGetValue(repo.CommonDir, out Entry? entry) ? entry.Snapshot : null;
    }

    /// <summary>Starts a background fetch when the cached list is missing or old; returns at once.</summary>
    public void WarmIfStale(RepoContext repo)
    {
        Entry entry = entries.GetOrAdd(repo.CommonDir, _ => new Entry());

        if (entry.IsStale(time.GetUtcNow()))
        {
            _ = StartFetch(repo, entry);
        }
    }

    public void Invalidate(RepoContext repo)
    {
        if (entries.TryGetValue(repo.CommonDir, out Entry? entry))
        {
            entry.MarkStale();
        }
    }

    /// <summary>Fetches now, or joins the fetch already running, and returns the fresh list.</summary>
    public Task<LfsLockSnapshot> RefreshAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Entry entry = entries.GetOrAdd(repo.CommonDir, _ => new Entry());
        return StartFetch(repo, entry).WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        shutdown.Cancel();
        shutdown.Dispose();
    }

    private Task<LfsLockSnapshot> StartFetch(RepoContext repo, Entry entry)
    {
        return entry.JoinOrStart(() => Task.Run(() => FetchAsync(repo, entry), CancellationToken.None));
    }

    private async Task<LfsLockSnapshot> FetchAsync(RepoContext repo, Entry entry)
    {
        LfsLockSnapshot snapshot;
        LfsLockSnapshot? previous;

        try
        {
            snapshot = await reader.ReadAsync(repo, shutdown.Token).ConfigureAwait(false);
            previous = entry.Finish(snapshot, time.GetUtcNow() + FreshFor);
        }
        catch (Exception)
        {
            entry.Abandon();
            throw;
        }

        if (HasChanged(previous, snapshot))
        {
            Changed?.Invoke(this, new LfsLocksChangedEventArgs(repo));
        }

        return snapshot;
    }

    private static bool HasChanged(LfsLockSnapshot? previous, LfsLockSnapshot fresh)
    {
        return previous is null ? fresh.Locks.Count > 0 || fresh.Error is not null : !fresh.HasSameContent(previous);
    }

    private sealed class Entry
    {
        private readonly object gate = new();
        private LfsLockSnapshot? snapshot;
        private DateTimeOffset staleAt = DateTimeOffset.MinValue;
        private Task<LfsLockSnapshot>? inflight;

        public LfsLockSnapshot? Snapshot
        {
            get
            {
                lock (gate)
                {
                    return snapshot;
                }
            }
        }

        public bool IsStale(DateTimeOffset now)
        {
            lock (gate)
            {
                return inflight is null && now >= staleAt;
            }
        }

        public void MarkStale()
        {
            lock (gate)
            {
                staleAt = DateTimeOffset.MinValue;
            }
        }

        public Task<LfsLockSnapshot> JoinOrStart(Func<Task<LfsLockSnapshot>> start)
        {
            lock (gate)
            {
                inflight ??= start();
                return inflight;
            }
        }

        public void Abandon()
        {
            lock (gate)
            {
                inflight = null;
            }
        }

        public LfsLockSnapshot? Finish(LfsLockSnapshot fresh, DateTimeOffset newStaleAt)
        {
            lock (gate)
            {
                LfsLockSnapshot? previous = snapshot;
                snapshot = fresh;
                staleAt = newStaleAt;
                inflight = null;
                return previous;
            }
        }
    }
}
