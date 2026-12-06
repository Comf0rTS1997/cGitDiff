using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Lfs;

public sealed class LfsLockCacheTests : IDisposable
{
    private static readonly LfsLock Held = new("1", "art/logo.psd", "Alice", false, null);

    private readonly TempRepo repo = TempRepo.Init();
    private readonly LfsFakeClock clock = new();
    private readonly LfsFakeLockReader reader;
    private readonly LfsLockCache cache;

    public LfsLockCacheTests()
    {
        reader = new LfsFakeLockReader(clock);
        cache = new LfsLockCache(reader, clock);
    }

    public void Dispose()
    {
        cache.Dispose();
        repo.Dispose();
    }

    [Fact]
    public async Task Warming_fetches_once_in_the_background_and_peek_then_answers()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);
        reader.Locks = [Held];
        var changed = new TaskCompletionSource();
        cache.Changed += (_, _) => changed.TrySetResult();

        Assert.Null(cache.Peek(context));
        cache.WarmIfStale(context);
        cache.WarmIfStale(context);
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(1, reader.Calls);
        Assert.Equal("Alice", cache.Peek(context)?.Find("ART/logo.psd")?.Owner);
    }

    [Fact]
    public async Task A_second_warm_while_the_fetch_runs_joins_it()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);
        reader.Gate = new TaskCompletionSource();

        Task<LfsLockSnapshot> first = cache.RefreshAsync(context, CancellationToken.None);
        Task<LfsLockSnapshot> second = cache.RefreshAsync(context, CancellationToken.None);
        cache.WarmIfStale(context);
        reader.Gate.SetResult();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(1, reader.Calls);
    }

    [Fact]
    public async Task A_fresh_list_is_not_fetched_again_until_it_ages_or_is_invalidated()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);
        await cache.RefreshAsync(context, CancellationToken.None);

        cache.WarmIfStale(context);
        await Task.Delay(50);
        Assert.Equal(1, reader.Calls);

        clock.Advance(LfsLockCache.FreshFor + TimeSpan.FromSeconds(1));
        cache.WarmIfStale(context);
        await WaitForCallsAsync(2);

        cache.Invalidate(context);
        cache.WarmIfStale(context);
        await WaitForCallsAsync(3);
    }

    [Fact]
    public async Task Changed_is_raised_only_when_the_locks_differ()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);
        int raised = 0;
        cache.Changed += (_, _) => Interlocked.Increment(ref raised);

        await cache.RefreshAsync(context, CancellationToken.None);
        Assert.Equal(0, Volatile.Read(ref raised));

        reader.Locks = [Held];
        await cache.RefreshAsync(context, CancellationToken.None);
        await cache.RefreshAsync(context, CancellationToken.None);

        Assert.Equal(1, Volatile.Read(ref raised));
    }

    [Fact]
    public async Task A_failed_fetch_is_kept_as_an_error_snapshot()
    {
        RepoContext context = await GitTestContext.Shared.OpenAsync(repo.Path);
        reader.Error = "server unreachable";

        LfsLockSnapshot snapshot = await cache.RefreshAsync(context, CancellationToken.None);

        Assert.Equal("server unreachable", snapshot.Error);
        Assert.Equal("server unreachable", cache.Peek(context)?.Error);
    }

    private async Task WaitForCallsAsync(int expected)
    {
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);

        while (reader.Calls < expected && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        Assert.Equal(expected, reader.Calls);
    }
}
