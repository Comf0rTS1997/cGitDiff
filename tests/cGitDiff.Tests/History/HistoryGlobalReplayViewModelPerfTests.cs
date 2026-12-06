using System.Diagnostics;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Tests.App;
using Xunit.Abstractions;

namespace cGitDiff.Tests.History;

/// <summary>What the replay view model costs the UI thread on the big repositories: opening, a frame at the fastest speed, a seek and the quit.</summary>
[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class HistoryGlobalReplayViewModelPerfTests
{
    private const int Seeks = 20;
    private const int SeekSeed = 20261112;
    private const int OpeningRuns = 5;
    private const int MaxFrames = 20000;
    private const double GrowthFactor = 3;
    private const double GrowthSlackMilliseconds = 0.3;
    private static readonly TimeSpan OpeningLimit = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan FrameP95Limit = TimeSpan.FromMilliseconds(16);
    private static readonly TimeSpan WorstLimit = TimeSpan.FromMilliseconds(33);

    private readonly LargeRepoFixture large;
    private readonly HugeRepoFixture huge;
    private readonly ITestOutputHelper output;

    public HistoryGlobalReplayViewModelPerfTests(LargeRepoFixture large, HugeRepoFixture huge, ITestOutputHelper output)
    {
        this.large = large;
        this.huge = huge;
        this.output = output;
    }

    [Fact]
    public async Task P3g_opening_the_replay_of_a_100k_repository_holds_the_ui_thread_for_at_most_50_ms()
    {
        using HistoryGlobalReplayTestHost host = await OpenAsync(await huge.OpenAsync());
        var samples = new List<TimeSpan>();

        for (int run = 0; run < OpeningRuns; run++)
        {
            samples.Add(await OpeningCostAsync(host));
        }

        var result = new PerfResult("P3g open the replay 100k, UI thread", samples.Order().ElementAt(samples.Count / 2), samples);
        PerfMeasure.AssertWithin(result, OpeningLimit, output);
        Assert.True(samples.Max() <= OpeningLimit, $"The worst opening held the UI thread for {samples.Max().TotalMilliseconds:F1} ms.");
    }

    [Fact]
    public async Task P3h_a_frame_at_the_fastest_speed_costs_the_view_model_16_ms_at_the_95th_percentile_and_does_not_grow_with_the_repository()
    {
        List<double> hugeFrames = await FramesAsync(await huge.OpenAsync());
        List<double> largeFrames = await FramesAsync(await large.OpenAsync());
        double hugeMedian = Percentile(hugeFrames, 0.5);
        double largeMedian = Percentile(largeFrames, 0.5);
        double p95 = Percentile(hugeFrames, 0.95);
        output.WriteLine($"P3h replay frames 100k: {hugeFrames.Count} frames, median {hugeMedian:F3} ms, p95 {p95:F3} ms, worst {hugeFrames.Max():F3} ms; 50k: {largeFrames.Count} frames, median {largeMedian:F3} ms.");

        Assert.True(p95 <= FrameP95Limit.TotalMilliseconds, $"The 95th percentile of a replay frame is {p95:F2} ms.");
        Assert.True(hugeFrames.Max() <= WorstLimit.TotalMilliseconds, $"The worst replay frame took {hugeFrames.Max():F2} ms.");
        Assert.True(hugeMedian <= (largeMedian * GrowthFactor) + GrowthSlackMilliseconds, $"A frame costs {hugeMedian:F3} ms on 100k commits and {largeMedian:F3} ms on 50k, so its work grows with the repository.");
    }

    [Fact]
    public async Task P3i_twenty_random_seeks_and_the_quit_of_a_100k_replay_each_stay_within_33_ms_of_view_model_work()
    {
        using HistoryGlobalReplayTestHost host = await OpenAsync(await huge.OpenAsync());
        await host.EnterAsync();
        var random = new Random(SeekSeed);
        var seeks = new List<TimeSpan>();

        for (int seek = 0; seek < Seeks; seek++)
        {
            double fraction = random.NextDouble();
            long start = Stopwatch.GetTimestamp();
            host.Replay.Seek(fraction);
            seeks.Add(Stopwatch.GetElapsedTime(start));
        }

        long quitStart = Stopwatch.GetTimestamp();
        host.Replay.Quit();
        TimeSpan quit = Stopwatch.GetElapsedTime(quitStart);
        output.WriteLine($"P3i replay seeks 100k: worst {seeks.Max().TotalMilliseconds:F2} ms of {Seeks}; quit {quit.TotalMilliseconds:F2} ms.");

        Assert.True(seeks.Max() <= WorstLimit, $"The worst seek took {seeks.Max().TotalMilliseconds:F1} ms.");
        Assert.True(quit <= WorstLimit, $"Quitting took {quit.TotalMilliseconds:F1} ms.");
    }

    private static async Task<HistoryGlobalReplayTestHost> OpenAsync(RepoContext repo)
    {
        var host = new HistoryGlobalReplayTestHost(GitTestContext.Shared, repo, new HistoryGlobalReplayFakeTime(), new FakeUiDispatcher());
        await host.LoadAsync();
        return host;
    }

    /// <summary>The time the UI thread spends opening the replay: the whole opening less the plan build, which runs on a pool thread.</summary>
    private static async Task<TimeSpan> OpeningCostAsync(HistoryGlobalReplayTestHost host)
    {
        TimeSpan build = TimeSpan.Zero;
        host.Replay.DropPlan();
        host.Replay.PlanBuilder = (layout, token) =>
        {
            long buildStart = Stopwatch.GetTimestamp();
            HistoryGlobalReplayPlan plan = HistoryGlobalReplayPlan.Build(layout, token);
            build = Stopwatch.GetElapsedTime(buildStart);
            return plan;
        };

        long start = Stopwatch.GetTimestamp();
        await host.EnterAsync();
        TimeSpan total = Stopwatch.GetElapsedTime(start);
        host.Replay.Quit();
        return total - build;
    }

    private static async Task<List<double>> FramesAsync(RepoContext repo)
    {
        using HistoryGlobalReplayTestHost host = await OpenAsync(repo);
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.YearPerSecond;
        var frames = new List<double>();

        while (host.Replay.IsPlaying && frames.Count < MaxFrames)
        {
            long start = Stopwatch.GetTimestamp();
            host.Time.Elapse(HistoryGlobalReplayViewModel.TickInterval);
            frames.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        Assert.False(host.Replay.IsPlaying, "The replay should reach its end within the frame budget of the test.");
        return frames;
    }

    private static double Percentile(List<double> values, double share)
    {
        List<double> ordered = [.. values.Order()];
        return ordered[Math.Min(ordered.Count - 1, (int)(ordered.Count * share))];
    }
}
