using System.Diagnostics;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Support;

/// <summary>The timings of one measured operation.</summary>
public sealed record PerfResult(string Name, TimeSpan Median, IReadOnlyList<TimeSpan> Samples);

/// <summary>Runs one warm-up and then the median of five, writes the timings to the test output and asserts a limit.</summary>
public static class PerfMeasure
{
    public const int WarmupRuns = 1;
    public const int MeasuredRuns = 5;

    public static async Task<PerfResult> MeasureAsync(string name, Func<Task> work)
    {
        for (int i = 0; i < WarmupRuns; i++)
        {
            await work();
        }

        var samples = new List<TimeSpan>(MeasuredRuns);

        for (int i = 0; i < MeasuredRuns; i++)
        {
            long start = Stopwatch.GetTimestamp();
            await work();
            samples.Add(Stopwatch.GetElapsedTime(start));
        }

        return Summarize(name, samples);
    }

    public static PerfResult Measure(string name, Action work)
    {
        return TestAsync.Run(MeasureAsync(name, () =>
        {
            work();
            return Task.CompletedTask;
        }));
    }

    public static void AssertWithin(PerfResult result, TimeSpan limit, ITestOutputHelper output)
    {
        string samples = string.Join(", ", result.Samples.Select(s => $"{s.TotalMilliseconds:F1}"));
        output.WriteLine($"{result.Name}: median {result.Median.TotalMilliseconds:F1} ms (limit {limit.TotalMilliseconds:F0} ms); samples [{samples}] ms");
        Assert.True(result.Median <= limit, $"{result.Name} took {result.Median.TotalMilliseconds:F1} ms, limit is {limit.TotalMilliseconds:F0} ms.");
    }

    public static long MeasureHeapGrowth(Func<object> build)
    {
        long before = ForceCollect();
        object kept = build();
        long after = ForceCollect();
        GC.KeepAlive(kept);
        return after - before;
    }

    private static long ForceCollect()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
        return GC.GetTotalMemory(true);
    }

    private static PerfResult Summarize(string name, List<TimeSpan> samples)
    {
        TimeSpan median = samples.OrderBy(s => s).ElementAt(samples.Count / 2);
        return new PerfResult(name, median, samples);
    }
}
