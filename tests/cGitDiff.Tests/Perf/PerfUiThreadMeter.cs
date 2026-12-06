using System.Diagnostics;
using System.Windows.Threading;

namespace cGitDiff.Tests.Perf;

/// <summary>What the UI thread did while the meter ran: the sum of its dispatcher operations and the longest single one.</summary>
public sealed record PerfUiThreadReport(TimeSpan Busy, TimeSpan Longest, int Operations);

/// <summary>Times every dispatcher operation, so a test can say how long the UI thread was busy, which is what a user feels as a frozen window.</summary>
public sealed class PerfUiThreadMeter : IDisposable
{
    private readonly Dispatcher dispatcher;
    private readonly Lock gate = new();
    private readonly Dictionary<DispatcherOperation, long> running = [];
    private TimeSpan busy;
    private TimeSpan longest;
    private int operations;

    private PerfUiThreadMeter(Dispatcher dispatcher)
    {
        this.dispatcher = dispatcher;
        dispatcher.Hooks.OperationStarted += OnStarted;
        dispatcher.Hooks.OperationCompleted += OnCompleted;
        dispatcher.Hooks.OperationAborted += OnAborted;
    }

    public static PerfUiThreadMeter Start(Dispatcher dispatcher)
    {
        return new PerfUiThreadMeter(dispatcher);
    }

    public PerfUiThreadReport Report()
    {
        lock (gate)
        {
            return new PerfUiThreadReport(busy, longest, operations);
        }
    }

    public void Dispose()
    {
        dispatcher.Hooks.OperationStarted -= OnStarted;
        dispatcher.Hooks.OperationCompleted -= OnCompleted;
        dispatcher.Hooks.OperationAborted -= OnAborted;
    }

    private void OnStarted(object? sender, DispatcherHookEventArgs e)
    {
        lock (gate)
        {
            running[e.Operation] = Stopwatch.GetTimestamp();
        }
    }

    private void OnAborted(object? sender, DispatcherHookEventArgs e)
    {
        lock (gate)
        {
            running.Remove(e.Operation);
        }
    }

    private void OnCompleted(object? sender, DispatcherHookEventArgs e)
    {
        lock (gate)
        {
            if (!running.Remove(e.Operation, out long started))
            {
                return;
            }

            TimeSpan elapsed = Stopwatch.GetElapsedTime(started);
            busy += elapsed;
            longest = elapsed > longest ? elapsed : longest;
            operations++;
        }
    }
}
