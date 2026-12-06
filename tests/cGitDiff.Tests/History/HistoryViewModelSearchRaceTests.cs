using cGitDiff.History;
using cGitDiff.Tests.Shell;

namespace cGitDiff.Tests.History;

/// <summary>A commit-id search waits for git to resolve the id; a search that overtakes it must stay in charge.</summary>
public sealed class HistoryViewModelSearchRaceTests
{
    private const int Commits = 60;
    private const int SearchedIndex = 7;

    private sealed class SlowFirstResolve
    {
        private readonly TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int calls;

        public Task Entered => entered.Task;

        public void Release()
        {
            release.TrySetResult();
        }

        public Task HookAsync(string revision)
        {
            if (Interlocked.Increment(ref calls) != 1)
            {
                return Task.CompletedTask;
            }

            entered.TrySetResult();
            return release.Task;
        }
    }

    private static string Prefix()
    {
        return HistoryTestGraph.IdOf("c7").ToString()[..8];
    }

    private static async Task<(HistoryTestHost Host, ManualTimeProvider Time, SlowFirstResolve Slow, Task FirstLoad)> OvertakenAsync()
    {
        var time = new ManualTimeProvider();
        var host = new HistoryTestHost(HistoryTestGraph.Linear(Commits), time);
        var slow = new SlowFirstResolve();
        host.Logs.ResolveHook = slow.HookAsync;
        await host.Model.ActivateAsync(null, CancellationToken.None);
        Task activationLoad = host.Model.LoadTask;

        host.Model.SearchText = Prefix();
        time.Timers.Last().Fire();
        await slow.Entered.WaitAsync(TimeSpan.FromSeconds(5));
        await HistoryTestHost.WaitUntilAsync(() => !ReferenceEquals(host.Model.LoadTask, activationLoad));
        Task firstLoad = host.Model.LoadTask;

        await host.Model.SearchNowCommand.ExecuteAsync(null);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.SelectedCommit == SearchedIndex);
        return (host, time, slow, firstLoad);
    }

    [Fact]
    public async Task A_search_that_resolves_late_does_not_replace_the_load_of_the_search_that_overtook_it()
    {
        (HistoryTestHost host, _, SlowFirstResolve slow, Task firstLoad) = await OvertakenAsync();
        using HistoryTestHost owned = host;

        slow.Release();
        await firstLoad.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(Commits, host.Model.Rows.Count);
        Assert.Equal(SearchedIndex, host.Model.SelectedCommit);
        Assert.True(host.Model.IsDetailsOpen);
        Assert.False(host.Model.IsLoading);
    }

    [Fact]
    public async Task The_commit_a_late_search_resolved_is_not_selected_by_the_next_plain_load()
    {
        (HistoryTestHost host, ManualTimeProvider time, SlowFirstResolve slow, Task firstLoad) = await OvertakenAsync();
        using HistoryTestHost owned = host;
        slow.Release();
        await firstLoad.WaitAsync(TimeSpan.FromSeconds(5));

        int streams = host.Logs.Queries.Count;
        host.Model.SearchText = string.Empty;
        time.Timers.Last().Fire();
        await HistoryTestHost.WaitUntilAsync(() => host.Logs.Queries.Count == streams + 1);
        await HistoryTestHost.WaitUntilAsync(() => !host.Model.IsLoading);

        Assert.Equal(HistoryRowViewModel.NoCommit, host.Model.SelectedCommit);
    }

    [Fact]
    public async Task A_commit_id_search_selects_its_commit_even_when_the_debounce_of_the_typing_is_still_pending()
    {
        var time = new ManualTimeProvider();
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(Commits), time);
        await host.Model.ActivateAsync(null, CancellationToken.None);

        host.Model.SearchText = Prefix();
        await host.Model.SearchNowCommand.ExecuteAsync(null);

        Assert.Equal(SearchedIndex, host.Model.SelectedCommit);
        Assert.Null(host.Logs.Queries[^1].Grep);
        Assert.False(host.Model.IsFiltered);
        Assert.True(host.Model.IsDetailsOpen);
    }
}
