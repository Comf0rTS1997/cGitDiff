using cGitDiff.Changes;

namespace cGitDiff.Tests.Changes;

public sealed class ChangesRefreshCoalescerTests
{
    [Fact]
    public async Task Runs_one_refresh_for_one_request()
    {
        int runs = 0;
        var coalescer = new ChangesRefreshCoalescer(_ =>
        {
            runs++;
            return Task.CompletedTask;
        });

        await coalescer.RequestAsync(CancellationToken.None);

        Assert.Equal(1, runs);
    }

    [Fact]
    public async Task A_burst_during_a_running_refresh_costs_exactly_one_more_run()
    {
        int runs = 0;
        var firstRunHeld = new TaskCompletionSource();
        var coalescer = new ChangesRefreshCoalescer(async _ =>
        {
            runs++;

            if (runs == 1)
            {
                await firstRunHeld.Task;
            }
        });

        Task running = coalescer.RequestAsync(CancellationToken.None);
        await coalescer.RequestAsync(CancellationToken.None);
        await coalescer.RequestAsync(CancellationToken.None);
        await coalescer.RequestAsync(CancellationToken.None);
        Assert.Equal(1, runs);

        firstRunHeld.SetResult();
        await running;

        Assert.Equal(2, runs);
    }

    [Fact]
    public async Task Never_runs_two_refreshes_at_once()
    {
        int active = 0;
        int peak = 0;
        var release = new TaskCompletionSource();
        var coalescer = new ChangesRefreshCoalescer(async _ =>
        {
            peak = Math.Max(peak, Interlocked.Increment(ref active));
            await release.Task;
            Interlocked.Decrement(ref active);
        });

        Task first = coalescer.RequestAsync(CancellationToken.None);
        Task second = coalescer.RequestAsync(CancellationToken.None);
        release.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(1, peak);
    }

    [Fact]
    public async Task Accepts_new_requests_after_a_refresh_failed()
    {
        int runs = 0;
        var coalescer = new ChangesRefreshCoalescer(_ =>
        {
            runs++;
            return runs == 1 ? Task.FromException(new IOException("first run fails")) : Task.CompletedTask;
        });

        await Assert.ThrowsAsync<IOException>(() => coalescer.RequestAsync(CancellationToken.None));
        await coalescer.RequestAsync(CancellationToken.None);

        Assert.Equal(2, runs);
    }

    [Fact]
    public async Task Stops_after_the_running_refresh_when_cancelled()
    {
        int runs = 0;
        using var cancel = new CancellationTokenSource();
        var held = new TaskCompletionSource();
        var coalescer = new ChangesRefreshCoalescer(async _ =>
        {
            runs++;
            await held.Task;
        });

        Task running = coalescer.RequestAsync(cancel.Token);
        await coalescer.RequestAsync(cancel.Token);
        await cancel.CancelAsync();
        held.SetResult();
        await running;

        Assert.Equal(1, runs);
    }
}
