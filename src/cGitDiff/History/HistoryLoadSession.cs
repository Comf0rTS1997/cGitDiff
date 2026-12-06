using cGitDiff.Core.Git;
using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>One load of the log: the store and layout it fills, the pull-on-demand pump over the stream, and the rows the view has asked for.</summary>
public sealed class HistoryLoadSession : IDisposable
{
    private const int PrefetchRows = 300;

    private readonly Lock gate = new();
    private readonly Lock sourceGate = new();
    private readonly CancellationTokenSource cancellation;
    private readonly CancellationToken token;
    private readonly List<PendingSeek> seeks = [];
    private int wantedRows = HistoryCommitBatch.BatchSize;
    private TaskCompletionSource? demand;
    private bool disposed;

    public HistoryLoadSession(HistoryGraphLayoutOptions layoutOptions, CancellationToken parent)
    {
        Store = new HistoryCommitStore();
        Layout = new HistoryGraphLayout(layoutOptions);
        cancellation = CancellationTokenSource.CreateLinkedTokenSource(parent);
        token = cancellation.Token;
    }

    public HistoryCommitStore Store { get; }

    public HistoryGraphLayout Layout { get; }

    /// <summary>The token of this load; it stays readable after the session is disposed.</summary>
    public CancellationToken Token => token;

    /// <summary>True once the stream has ended, so every commit of the query is in the store.</summary>
    public bool IsComplete { get; private set; }

    public void Cancel()
    {
        lock (sourceGate)
        {
            if (!disposed)
            {
                cancellation.Cancel();
            }
        }

        FinishSeeks();
        Wake();
    }

    /// <summary>Stops the load and releases its token source; calling it again, or Cancel afterwards, does nothing.</summary>
    public void Dispose()
    {
        lock (sourceGate)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            cancellation.Cancel();
            cancellation.Dispose();
        }

        FinishSeeks();
        Wake();
    }

    /// <summary>Asks the pump to keep the store filled up to this many rows plus a prefetch margin.</summary>
    public void RequestRows(int lastVisibleRow)
    {
        lock (gate)
        {
            wantedRows = Math.Max(wantedRows, lastVisibleRow + PrefetchRows);
        }

        Wake();
    }

    /// <summary>Pulls batches until the commit is stored; false when the stream ended or was cancelled without it.</summary>
    public Task<bool> SeekAsync(GitObjectId id)
    {
        Task<bool> result;

        lock (gate)
        {
            if (Store.Contains(id))
            {
                return Task.FromResult(true);
            }

            if (IsComplete || token.IsCancellationRequested)
            {
                return Task.FromResult(false);
            }

            var seek = new PendingSeek(id, new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously));
            seeks.Add(seek);
            result = seek.Done.Task;
        }

        Wake();
        return result;
    }

    /// <summary>Appends each batch to the store and layout, reports it, then waits until rows are wanted again.</summary>
    public async Task PumpAsync(IAsyncEnumerable<HistoryCommitBatch> batches, Action<int, int> appended)
    {
        try
        {
            await using IAsyncEnumerator<HistoryCommitBatch> enumerator = batches.GetAsyncEnumerator(token);

            while (await enumerator.MoveNextAsync())
            {
                HistoryCommitBatch batch = enumerator.Current;
                int first = Store.Count;
                int added = Store.Append(batch.Commits);
                Layout.Extend(Store);
                appended(first, added);
                ResolveSeeks();

                if (batch.IsLast)
                {
                    break;
                }

                await WaitForDemandAsync();
            }

            IsComplete = true;
        }
        finally
        {
            FinishSeeks();
        }
    }

    private async Task WaitForDemandAsync()
    {
        while (true)
        {
            Task waiting;

            lock (gate)
            {
                if (token.IsCancellationRequested || Store.Count < wantedRows || seeks.Count > 0)
                {
                    return;
                }

                demand = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                waiting = demand.Task;
            }

            await waiting;
        }
    }

    private void Wake()
    {
        TaskCompletionSource? waiting;

        lock (gate)
        {
            waiting = demand;
            demand = null;
        }

        waiting?.TrySetResult();
    }

    private void ResolveSeeks()
    {
        List<PendingSeek> found;

        lock (gate)
        {
            found = seeks.FindAll(seek => Store.Contains(seek.Id));
            seeks.RemoveAll(seek => Store.Contains(seek.Id));
        }

        foreach (PendingSeek seek in found)
        {
            seek.Done.TrySetResult(true);
        }
    }

    private void FinishSeeks()
    {
        PendingSeek[] open;

        lock (gate)
        {
            open = [.. seeks];
            seeks.Clear();
        }

        foreach (PendingSeek seek in open)
        {
            seek.Done.TrySetResult(false);
        }
    }

    private readonly record struct PendingSeek(GitObjectId Id, TaskCompletionSource<bool> Done);
}
