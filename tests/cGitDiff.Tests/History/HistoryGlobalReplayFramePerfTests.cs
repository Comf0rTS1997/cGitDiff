using System.Diagnostics;
using System.Windows;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Support;
using Xunit.Abstractions;
using static cGitDiff.Tests.History.HistoryGlobalReplayRenderKit;

namespace cGitDiff.Tests.History;

/// <summary>R11: what a replay frame costs the UI thread on the 100k repository, and that it does not grow with the length of the history.</summary>
[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class HistoryGlobalReplayFramePerfTests
{
    private const double FitZoom = 0;
    private const double CanvasWidth = 1920;
    private const double CanvasHeight = 1080;
    private const int WarmupFrames = 40;
    private const int SeekCount = 20;
    private const int SeekSeed = 20261112;
    private const int SmallHistory = 10_000;
    private const int LargeHistory = 100_000;
    private const int FramesPerComparison = 150;
    private const int CommitsPerComparisonFrame = 40;
    private const double PercentileOfFrames = 0.95;
    private const double GrowthTolerance = 1.25;
    private const double TimeGrowthTolerance = 3;
    private const double FrameMillisecondsPerSecond = 1000;
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(16);
    private static readonly TimeSpan P95Limit = TimeSpan.FromMilliseconds(16);
    private static readonly TimeSpan WorstLimit = TimeSpan.FromMilliseconds(33);

    private readonly HugeRepoFixture huge;
    private readonly WpfAppFixture wpf;
    private readonly ITestOutputHelper output;

    public HistoryGlobalReplayFramePerfTests(HugeRepoFixture huge, WpfAppFixture wpf, ITestOutputHelper output)
    {
        this.huge = huge;
        this.wpf = wpf;
        this.output = output;
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(PlainZoom)]
    [InlineData(HistoryGlobalMetrics.OverviewBelowZoom * 1.5)]
    [InlineData(HistoryGlobalMetrics.OverviewBelowZoom / 2)]
    [InlineData(FitZoom)]
    public async Task Playback_at_the_fastest_speed_costs_the_ui_thread_16_ms_at_p95_and_33_ms_worst_per_frame(double zoom)
    {
        RepoContext repo = await huge.OpenAsync();
        using var host = new HistoryGlobalTestHost(GitTestContext.Shared, repo, new FakeUiDispatcher());
        TimeSpan[] frames = [];

        await wpf.RunAsync(async () =>
        {
            Rig rig = await OpenAsync(host, zoom);
            frames = PlayAtTopSpeed(rig);
            Assert.True(rig.Canvas.ChunkCount > 0, "The replay drew no chunk.");
        });

        AssertFrames(zoom == FitZoom ? "playback fitted" : $"playback at {zoom * 100:F1} % zoom", frames);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(FitZoom)]
    public async Task Twenty_random_seeks_draw_within_33_ms_each(double zoom)
    {
        RepoContext repo = await huge.OpenAsync();
        using var host = new HistoryGlobalTestHost(GitTestContext.Shared, repo, new FakeUiDispatcher());
        var samples = new List<TimeSpan>();

        await wpf.RunAsync(async () =>
        {
            Rig rig = await OpenAsync(host, zoom);
            var random = new Random(SeekSeed);
            Warm(rig);

            for (int i = 0; i < SeekCount; i++)
            {
                samples.Add(rig.DrawAt(1 + random.Next(rig.Plan.Count), TimeSpan.FromSeconds(i + 1)));
                Assert.True(rig.Canvas.ChunkCount > 0, "A seek drew no chunk.");
            }
        });

        output.WriteLine($"seeks at {(zoom == FitZoom ? "fit" : $"{zoom * 100:F0} %")}: {string.Join(", ", samples.Select(sample => $"{sample.TotalMilliseconds:F1}"))} ms");
        Assert.True(samples.Max() <= WorstLimit, $"The slowest seek took {samples.Max().TotalMilliseconds:F1} ms, limit {WorstLimit.TotalMilliseconds:F0} ms.");
    }

    [Fact]
    public async Task Quitting_draws_the_full_map_again_within_33_ms_with_or_without_a_cached_view()
    {
        RepoContext repo = await huge.OpenAsync();
        using var host = new HistoryGlobalTestHost(GitTestContext.Shared, repo, new FakeUiDispatcher());
        TimeSpan cached = TimeSpan.Zero;
        TimeSpan cold = TimeSpan.Zero;

        await wpf.RunAsync(async () =>
        {
            Rig rig = await OpenAsync(host, 1);
            HistoryGlobalCamera camera = host.Model.Camera;
            double zoom = camera.Zoom;
            double centerX = camera.WorldX(camera.ViewWidth / 2);
            double centerY = camera.WorldY(camera.ViewHeight / 2);
            Warm(rig);
            rig.Show(null);
            camera.CenterOn(centerX, centerY, zoom);
            rig.Canvas.RenderAt(TimeSpan.FromSeconds(1));

            rig.DrawAt(rig.Plan.Count / 2, TimeSpan.FromSeconds(2));
            rig.Show(null);
            camera.CenterOn(centerX, centerY, zoom);
            cached = Time(() => rig.Canvas.RenderAt(TimeSpan.FromSeconds(3)));
            Assert.True(rig.Canvas.ChunkCount > 0, "Quitting drew no chunk.");

            rig.DrawAt(rig.Plan.Count / 3, TimeSpan.FromSeconds(4));
            rig.Show(null);
            cold = Time(() => rig.Canvas.RenderAt(TimeSpan.FromSeconds(5)));
        });

        output.WriteLine($"quit: cold {cold.TotalMilliseconds:F1} ms, view drawn before the replay {cached.TotalMilliseconds:F1} ms");
        Assert.True(cold <= WorstLimit, $"Quitting at another place took {cold.TotalMilliseconds:F1} ms.");
        Assert.True(cached <= WorstLimit, $"Quitting at the saved place took {cached.TotalMilliseconds:F1} ms.");
    }

    [Fact]
    public async Task The_work_of_a_replay_frame_does_not_grow_with_the_length_of_the_history()
    {
        Comparison small = await MeasureHistoryAsync(SmallHistory, false);
        Comparison large = await MeasureHistoryAsync(LargeHistory, false);

        output.WriteLine($"10k: {small.Items:F1} items and {small.Milliseconds:F3} ms per frame; 100k: {large.Items:F1} items and {large.Milliseconds:F3} ms per frame");
        Assert.True(large.Items <= small.Items * GrowthTolerance, $"A frame queries {large.Items:F1} items at 100k but {small.Items:F1} at 10k.");
        Assert.True(large.Milliseconds <= Math.Max(small.Milliseconds * TimeGrowthTolerance, P95Limit.TotalMilliseconds / 4), $"A frame takes {large.Milliseconds:F3} ms at 100k but {small.Milliseconds:F3} ms at 10k.");
    }

    [Fact]
    public async Task The_work_of_a_replay_frame_at_fit_zoom_does_not_grow_with_the_length_of_the_history()
    {
        Comparison small = await MeasureHistoryAsync(SmallHistory, true);
        Comparison large = await MeasureHistoryAsync(LargeHistory, true);

        output.WriteLine($"fit 10k: {small.RowsPerRedraw:F1} rows per redrawn chunk and {small.Milliseconds:F3} ms per frame; fit 100k: {large.RowsPerRedraw:F1} rows per redrawn chunk and {large.Milliseconds:F3} ms per frame");
        Assert.True(small.RowsPerRedraw > 0 && large.RowsPerRedraw > 0, "No chunk was redrawn at fit zoom.");
        Assert.True(large.RowsPerRedraw <= CommitsPerComparisonFrame * GrowthTolerance, $"A redrawn chunk counted {large.RowsPerRedraw:F1} rows at 100k for {CommitsPerComparisonFrame} new commits.");
        Assert.True(large.RowsPerRedraw <= small.RowsPerRedraw * GrowthTolerance, $"A redrawn chunk counts {large.RowsPerRedraw:F1} rows at 100k but {small.RowsPerRedraw:F1} at 10k.");
        Assert.True(large.Milliseconds <= Math.Max(small.Milliseconds * TimeGrowthTolerance, P95Limit.TotalMilliseconds / 4), $"A frame takes {large.Milliseconds:F3} ms at 100k but {small.Milliseconds:F3} ms at 10k.");
    }

    private async Task<Comparison> MeasureHistoryAsync(int commits, bool fitted)
    {
        var result = new Comparison(0, 0, 0);

        await wpf.RunAsync(() =>
        {
            using HistoryGlobalLayout layout = SyntheticLayout(commits);
            HistoryGlobalReplayPlan plan = PlanOf(layout);
            HistoryGlobalFrameBuilder builder = NewBuilder();
            HistoryGlobalCamera camera = CameraOver(layout, CanvasWidth, CanvasHeight);

            if (fitted)
            {
                camera.Fit();
            }

            int start = plan.Count / 2;
            RunComparisonFrames(layout, plan, builder, camera, start, WarmupFrames, fitted);
            long queried = builder.QueriedItemCount;
            long touched = builder.OverviewRowsTouched;
            long begin = Stopwatch.GetTimestamp();
            int redrawn = RunComparisonFrames(layout, plan, builder, camera, start + (WarmupFrames * CommitsPerComparisonFrame), FramesPerComparison, fitted);
            double milliseconds = Stopwatch.GetElapsedTime(begin).TotalMilliseconds / FramesPerComparison;
            double items = (double)(builder.QueriedItemCount - queried) / FramesPerComparison;
            double rowsPerRedraw = redrawn == 0 ? 0 : (double)(builder.OverviewRowsTouched - touched) / redrawn;
            result = new Comparison(items, milliseconds, rowsPerRedraw);
        });

        return result;
    }

    private static int RunComparisonFrames(HistoryGlobalLayout layout, HistoryGlobalReplayPlan plan, HistoryGlobalFrameBuilder builder, HistoryGlobalCamera camera, int firstCount, int frames, bool fitted)
    {
        int redrawn = 0;

        for (int frame = 0; frame < frames; frame++)
        {
            int count = firstCount + (frame * CommitsPerComparisonFrame);

            if (!fitted)
            {
                layout.TryGetPosition(plan.RowAt(count - 1), out double x, out double y);
                camera.CenterOn(x, y, 1);
            }

            redrawn += builder.Build(layout, camera, Dpi, false, Showing(plan, count)).BuiltCount;
        }

        return redrawn;
    }

    private static TimeSpan[] PlayAtTopSpeed(Rig rig)
    {
        Warm(rig);
        var frames = new List<TimeSpan>();
        long replaySeconds = rig.Plan.StartSeconds;
        TimeSpan now = TimeSpan.Zero;
        int last = 0;

        while (last < rig.Plan.Count)
        {
            now += Tick;
            replaySeconds = HistoryGlobalReplayClock.Advance(rig.Plan, replaySeconds, Tick, HistoryGlobalReplaySpeed.YearPerSecond);
            int count = Math.Max(last, rig.Plan.CountAt(replaySeconds));
            frames.Add(rig.DrawAt(Math.Max(1, count), now));

            if (count == last && replaySeconds >= rig.Plan.EndSeconds)
            {
                break;
            }

            last = count;
        }

        return [.. frames];
    }

    private static void Warm(Rig rig)
    {
        TimeSpan now = TimeSpan.Zero;

        for (int i = 0; i < WarmupFrames; i++)
        {
            now += Tick;
            rig.DrawAt(1 + (i * CommitsPerComparisonFrame), now);
        }
    }

    private void AssertFrames(string name, TimeSpan[] frames)
    {
        TimeSpan p95 = frames.Order().ElementAt((int)(frames.Length * PercentileOfFrames));
        TimeSpan worst = frames.Max();
        output.WriteLine($"{name}: {frames.Length} frames, p95 {p95.TotalMilliseconds:F2} ms, worst {worst.TotalMilliseconds:F2} ms, mean {frames.Average(frame => frame.TotalMilliseconds):F2} ms");
        Assert.True(p95 <= P95Limit, $"{name}: p95 {p95.TotalMilliseconds:F2} ms, limit {P95Limit.TotalMilliseconds:F0} ms.");
        Assert.True(worst <= WorstLimit, $"{name}: worst frame {worst.TotalMilliseconds:F2} ms, limit {WorstLimit.TotalMilliseconds:F0} ms.");
    }

    private static TimeSpan Time(Action work)
    {
        long start = Stopwatch.GetTimestamp();
        work();
        return Stopwatch.GetElapsedTime(start);
    }

    private static async Task<Rig> OpenAsync(HistoryGlobalTestHost host, double zoom)
    {
        await host.LoadAsync();
        var canvas = new HistoryGlobalCanvas { Model = host.Model };
        canvas.Measure(new Size(CanvasWidth, CanvasHeight));
        canvas.Arrange(new Rect(0, 0, CanvasWidth, CanvasHeight));
        host.Model.Camera.SetViewport(CanvasWidth, CanvasHeight);
        HistoryGlobalReplayPlan plan = HistoryGlobalReplayPlan.Build(host.Model.Layout!, CancellationToken.None);
        host.Model.Layout!.TryGetPosition(host.Model.Layout.HeadRow, out double x, out double y);

        if (zoom == FitZoom)
        {
            host.Model.Camera.Fit();
        }
        else
        {
            host.Model.Camera.CenterOn(x, y, Math.Max(zoom, host.Model.Camera.MinZoom));
        }

        return new Rig(host.Model, canvas, plan);
    }

    private sealed record Comparison(double Items, double Milliseconds, double RowsPerRedraw);

    private sealed record Rig(HistoryGlobalViewModel Model, HistoryGlobalCanvas Canvas, HistoryGlobalReplayPlan Plan)
    {
        public void Show(int? count)
        {
            Model.ApplyReveal(count is { } shown ? new HistoryGlobalReveal(Plan, shown) : null);
        }

        /// <summary>Reveals a count with the camera on its newest node, as the follow does, and times the frame the canvas draws for it.</summary>
        public TimeSpan DrawAt(int count, TimeSpan frameTime)
        {
            Show(count);
            Model.Layout!.TryGetPosition(Plan.RowAt(count - 1), out double x, out double y);
            Model.Camera.CenterOn(x, y);
            long start = Stopwatch.GetTimestamp();
            Canvas.RenderAt(frameTime);
            return Stopwatch.GetElapsedTime(start);
        }
    }
}
