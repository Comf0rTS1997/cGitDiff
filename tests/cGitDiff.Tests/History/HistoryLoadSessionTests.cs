using System.Runtime.CompilerServices;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.History;

[Collection(WpfCollection.Name)]
public sealed class HistoryLoadSessionTests
{
    private const int PagedCommits = 1200;
    private const int RaceRounds = 300;

    private readonly WpfAppFixture wpf;

    public HistoryLoadSessionTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    private static async Task<(HistoryLoadSession Session, Task Pump)> ParkedAsync()
    {
        var logs = new HistoryFakeLogService(HistoryTestGraph.Linear(PagedCommits));
        var session = new HistoryLoadSession(HistoryGraphLayoutOptions.Default, CancellationToken.None);
        IAsyncEnumerable<HistoryCommitBatch> stream = logs.StreamAsync(FakeWorkspace.MakeRepo("session-repo"), new HistoryLogQuery(), session.Token);
        Task pump = session.PumpAsync(stream, (_, _) =>
        {
        });
        await HistoryTestHost.WaitUntilAsync(() => session.Store.Count == HistoryCommitBatch.BatchSize);
        return (session, pump);
    }

    // The first page arrives at once; asking for the second one signals it and then blocks until the load is cancelled.
    private static async Task<(HistoryLoadSession Session, Task Pump, Task SecondPageRequested)> BlockedAfterFirstPageAsync()
    {
        var secondPageRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new HistoryLoadSession(HistoryGraphLayoutOptions.Default, CancellationToken.None);
        HistoryCommitHeader[] firstPage = HistoryTestGraph.Linear(PagedCommits).Take(HistoryCommitBatch.BatchSize).ToArray();
        Task pump = session.PumpAsync(BlockingStream(firstPage, secondPageRequested, session.Token), (_, _) =>
        {
        });
        await HistoryTestHost.WaitUntilAsync(() => session.Store.Count == HistoryCommitBatch.BatchSize);
        return (session, pump, secondPageRequested.Task);
    }

    private static async IAsyncEnumerable<HistoryCommitBatch> BlockingStream(HistoryCommitHeader[] firstPage, TaskCompletionSource secondPageRequested, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return new HistoryCommitBatch(firstPage, false);
        secondPageRequested.TrySetResult();
        await Task.Delay(Timeout.Infinite, cancellationToken);
    }

    private static void RunWhenSignalled(ManualResetEventSlim start, Action action)
    {
        start.Wait();
        action();
    }

    [Fact]
    public Task A_cancelled_and_disposed_session_ends_its_pump_with_a_cancellation() => wpf.RunAsync(async () =>
    {
        (HistoryLoadSession session, Task pump) = await ParkedAsync();

        session.Cancel();
        session.Dispose();
        Exception? error = await Record.ExceptionAsync(() => pump);

        Assert.IsAssignableFrom<OperationCanceledException>(error);
    });

    [Fact]
    public async Task Cancelling_or_disposing_a_session_twice_is_harmless()
    {
        (HistoryLoadSession session, Task pump) = await ParkedAsync();

        session.Cancel();
        session.Dispose();
        session.Cancel();
        session.Dispose();

        Assert.IsAssignableFrom<OperationCanceledException>(await Record.ExceptionAsync(() => pump));
    }

    [Fact]
    public async Task Disposing_a_session_alone_stops_its_load_and_answers_its_seeks()
    {
        (HistoryLoadSession session, Task pump, Task secondPageRequested) = await BlockedAfterFirstPageAsync();
        Task<bool> seek = session.SeekAsync(HistoryTestGraph.IdOf("elsewhere"));
        await secondPageRequested.WaitAsync(TimeSpan.FromSeconds(5));

        session.Dispose();

        Assert.True(session.Token.IsCancellationRequested);
        Assert.False(await seek.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.IsAssignableFrom<OperationCanceledException>(await Record.ExceptionAsync(() => pump));
    }

    [Fact]
    public async Task A_seek_for_a_commit_that_is_not_there_pulls_the_whole_stream_and_the_pump_then_ends_normally()
    {
        (HistoryLoadSession session, Task pump) = await ParkedAsync();

        bool found = await session.SeekAsync(HistoryTestGraph.IdOf("elsewhere")).WaitAsync(TimeSpan.FromSeconds(5));
        session.Dispose();

        Assert.False(found);
        Assert.Null(await Record.ExceptionAsync(() => pump));
        Assert.True(session.IsComplete);
        Assert.Equal(PagedCommits, session.Store.Count);
    }

    [Fact]
    public async Task Cancelling_and_disposing_a_session_from_two_threads_never_throws()
    {
        for (int round = 0; round < RaceRounds; round++)
        {
            var session = new HistoryLoadSession(HistoryGraphLayoutOptions.Default, CancellationToken.None);
            using var start = new ManualResetEventSlim();
            Task cancel = Task.Run(() => RunWhenSignalled(start, session.Cancel));
            Task dispose = Task.Run(() => RunWhenSignalled(start, session.Dispose));
            start.Set();

            await Task.WhenAll(cancel, dispose);

            Assert.True(session.Token.IsCancellationRequested);
        }
    }

    [Fact]
    public async Task A_second_seek_does_not_strand_the_first_one_when_the_session_is_cancelled()
    {
        (HistoryLoadSession session, Task pump) = await ParkedAsync();
        Task<bool> first = session.SeekAsync(HistoryTestGraph.IdOf("elsewhere-one"));
        Task<bool> second = session.SeekAsync(HistoryTestGraph.IdOf("elsewhere-two"));

        session.Cancel();
        bool[] answers = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal([false, false], answers);
        await Record.ExceptionAsync(() => pump);
    }

    [Fact]
    public async Task Two_pending_seeks_are_both_answered_as_their_commits_arrive()
    {
        (HistoryLoadSession session, Task pump) = await ParkedAsync();
        Task<bool> early = session.SeekAsync(HistoryTestGraph.IdOf("c700"));
        Task<bool> late = session.SeekAsync(HistoryTestGraph.IdOf("c1100"));

        bool[] answers = await Task.WhenAll(early, late).WaitAsync(TimeSpan.FromSeconds(5));
        await pump;

        Assert.Equal([true, true], answers);
        Assert.True(session.IsComplete);
    }

    [Fact]
    public async Task A_seek_on_a_cancelled_session_answers_false_at_once()
    {
        (HistoryLoadSession session, Task pump) = await ParkedAsync();
        session.Cancel();
        await Record.ExceptionAsync(() => pump);

        bool found = await session.SeekAsync(HistoryTestGraph.IdOf("c900")).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(found);
    }
}
