using System.Diagnostics;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using Xunit.Abstractions;

namespace cGitDiff.Tests.History;

[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class HistoryGlobalPerfTests
{
    private const long HeapLimitBytes = 150L * 1024 * 1024;
    private const int PositionsPerZoom = 24;
    private const int HitProbes = 2000;
    private const int OverlapWindows = 120;
    private const double OverlapWindowWidth = 4000;
    private const int FirstFrameMinRows = 1;
    private const double ViewportWidth = 1920;
    private const double ViewportHeight = 1080;
    private const string SearchWord = "fix";
    private static readonly TimeSpan Layout50kLimit = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan Layout100kLimit = TimeSpan.FromMilliseconds(3000);
    private static readonly TimeSpan QueryLimit = TimeSpan.FromMilliseconds(5);
    private static readonly TimeSpan FirstFrameLimit = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan RecomputeLimit = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan SearchLimit = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan HitLimit = TimeSpan.FromMilliseconds(1);

    private readonly LargeRepoFixture large;
    private readonly HugeRepoFixture huge;
    private readonly ITestOutputHelper output;

    public HistoryGlobalPerfTests(LargeRepoFixture large, HugeRepoFixture huge, ITestOutputHelper output)
    {
        this.large = large;
        this.huge = huge;
        this.output = output;
    }

    [Fact]
    public async Task P3_the_label_aware_layout_of_every_node_on_50k_stays_within_the_limit()
    {
        RepoContext repo = await large.OpenAsync();

        PerfResult result = await PerfMeasure.MeasureAsync("P3 layout 50k", async () => await LoadAsync(repo));

        PerfMeasure.AssertWithin(result, Layout50kLimit, output);
    }

    [Fact]
    public async Task P3_the_label_aware_layout_of_every_node_on_100k_stays_within_the_limit()
    {
        RepoContext repo = await huge.OpenAsync();

        PerfResult result = await PerfMeasure.MeasureAsync("P3 layout 100k", async () => await LoadAsync(repo));

        (HistoryGlobalLayout layout, _) = await LoadAsync(repo);
        output.WriteLine($"P3 100k: {layout.RowCount} rows, {layout.GetBounds().Width:F0} x {layout.GetBounds().Height:F0} world px, {layout.LaneCount} lanes, {layout.CutLaneCount} lane cuts");
        PerfMeasure.AssertWithin(result, Layout100kLimit, output);
    }

    [Fact]
    public async Task P3_the_layout_without_git_and_parsing_is_reported_for_100k()
    {
        RepoContext repo = await huge.OpenAsync();
        IReadOnlyList<HistoryCommitHeader> headers = await ReadAllHeadersAsync(repo);
        HistoryGlobalRefSet refs = await HistoryGlobalTestKit.LoadWithRefsAsync(repo, GitTestContext.Shared).ContinueWith(task => task.Result.Refs);

        PerfResult result = PerfMeasure.Measure("P3 layout only 100k", () =>
        {
            using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
            HistoryGlobalTestKit.AppendInBatches(layout, headers, HistoryCommitBatch.BatchSize);
        });

        PerfMeasure.AssertWithin(result, Layout100kLimit, output);
    }

    [Fact]
    public async Task P3b_a_full_hd_viewport_query_on_100k_takes_at_most_5_ms_and_returns_at_most_5000_drawables()
    {
        RepoContext repo = await huge.OpenAsync();
        (HistoryGlobalLayout layout, _) = await LoadAsync(repo);
        HistoryGlobalBounds bounds = layout.GetBounds();
        double fit = Math.Min(ViewportWidth / bounds.Width, ViewportHeight / bounds.Height);
        output.WriteLine($"Fit zoom on 100k: {fit * 100:F3} % of {bounds.Width:F0} x {bounds.Height:F0} world px");

        foreach (double zoom in new[] { 1.0, HistoryGlobalMetrics.LabelMinZoom, HistoryGlobalMetrics.ZoomMin, HistoryGlobalMetrics.OverviewBelowZoom, fit })
        {
            (TimeSpan median, TimeSpan worst, int drawables) = MeasureQueries(layout, bounds, zoom);
            output.WriteLine($"P3b zoom {zoom * 100:F3} %: median {median.TotalMilliseconds:F2} ms, worst {worst.TotalMilliseconds:F2} ms, drawables {drawables} (limits 5 ms, 5000)");
            Assert.True(median <= QueryLimit, $"The query at {zoom:P3} took {median.TotalMilliseconds:F2} ms.");
            Assert.True(drawables <= HistoryGlobalMetrics.MaxDrawables, $"The query at {zoom:P3} returned {drawables} drawables.");
        }
    }

    [Fact]
    public async Task Labels_of_the_100k_repository_never_overlap_another_label_a_node_or_an_edge_in_any_window()
    {
        RepoContext repo = await huge.OpenAsync();
        (HistoryGlobalLayout layout, _) = await LoadAsync(repo);
        HistoryGlobalBounds bounds = layout.GetBounds();
        var list = new HistoryGlobalDrawList();
        int labels = 0;

        for (int window = 0; window < OverlapWindows; window++)
        {
            double left = bounds.Left + (bounds.Width * window / OverlapWindows);
            layout.QueryDetailed(left, left + OverlapWindowWidth, true, list);
            labels += list.Labels.Length;
            HistoryGlobalOverlapChecker.AssertNoOverlap(list);
        }

        output.WriteLine($"No overlap in {OverlapWindows} windows of {OverlapWindowWidth} world px holding {labels} labels");
        Assert.True(labels > OverlapWindows);
    }

    [Fact]
    public async Task P3d_the_commit_store_layout_index_and_bitsets_of_100k_stay_within_150_MB()
    {
        RepoContext repo = await huge.OpenAsync();
        var kept = new List<object>();
        await LoadAsync(repo);

        long growth = PerfMeasure.MeasureHeapGrowth(() =>
        {
            (HistoryGlobalLayout layout, _) = TestAsync.Run(LoadAsync(repo));
            kept.Add(layout);
            return layout;
        });

        output.WriteLine($"P3d heap growth: {growth / 1024.0 / 1024.0:F1} MB (limit {HeapLimitBytes / 1024 / 1024} MB)");
        Assert.True(growth <= HeapLimitBytes, $"The Global layout grew the heap by {growth / 1024.0 / 1024.0:F1} MB.");
        GC.KeepAlive(kept);
    }

    [Fact]
    public async Task P3e_the_first_frame_data_of_a_50k_repository_arrives_while_the_history_is_still_streaming()
    {
        RepoContext repo = await large.OpenAsync();

        PerfResult result = await PerfMeasure.MeasureAsync("P3e first frame 50k", async () => await FirstFrameAsync(repo));

        PerfMeasure.AssertWithin(result, FirstFrameLimit, output);
    }

    [Fact]
    public async Task P3f_recomputing_the_highlight_sets_after_a_ref_change_on_100k_takes_at_most_50_ms()
    {
        RepoContext repo = await huge.OpenAsync();
        (HistoryGlobalLayout layout, HistoryGlobalRefSet refs) = await LoadAsync(repo);

        PerfResult result = PerfMeasure.Measure("P3f highlight recompute 100k", () => layout.RecomputeHighlightsOnly(refs));
        PerfResult retarget = PerfMeasure.Measure("P3f retarget 100k", () => Assert.Equal(HistoryGlobalRetarget.Applied, layout.Retarget(refs)));

        output.WriteLine($"P3f retarget with pills and columns: median {retarget.Median.TotalMilliseconds:F1} ms");
        PerfMeasure.AssertWithin(result, RecomputeLimit, output);
    }

    [Fact]
    public async Task P3f_searching_every_node_of_100k_takes_at_most_50_ms_per_keystroke()
    {
        RepoContext repo = await huge.OpenAsync();
        (HistoryGlobalLayout layout, _) = await LoadAsync(repo);

        foreach (string text in new[] { SearchWord, "f", "fi", "a", "release" })
        {
            HistoryGlobalSearchResult? hits = null;
            PerfResult result = PerfMeasure.Measure($"P3f search '{text}' 100k", () => hits = layout.Search(text, CancellationToken.None));
            output.WriteLine($"P3f search '{text}': {hits?.Count} hits");
            PerfMeasure.AssertWithin(result, SearchLimit, output);
        }
    }

    [Fact]
    public async Task P3f_the_hover_hit_test_on_100k_takes_at_most_1_ms()
    {
        RepoContext repo = await huge.OpenAsync();
        (HistoryGlobalLayout layout, _) = await LoadAsync(repo);
        double[] probes = HitProbeXs(layout);

        PerfResult result = PerfMeasure.Measure("P3f hit test 100k (per probe)", () =>
        {
            foreach (double x in probes)
            {
                layout.HitTest(x, HistoryGlobalMetrics.PaddingTop + (HistoryGlobalMetrics.LaneHeight * 3), HistoryGlobalMetrics.HitRadiusSlack, true);
            }
        });

        var perProbe = TimeSpan.FromTicks(result.Median.Ticks / probes.Length);
        output.WriteLine($"P3f hit test: {perProbe.TotalMilliseconds * 1000:F1} us per probe over {probes.Length} probes");
        Assert.True(perProbe <= HitLimit, $"One hit test took {perProbe.TotalMilliseconds:F3} ms.");
    }

    private static (TimeSpan Median, TimeSpan Worst, int Drawables) MeasureQueries(HistoryGlobalLayout layout, HistoryGlobalBounds bounds, double zoom)
    {
        double width = ViewportWidth / zoom;
        var list = new HistoryGlobalDrawList();
        var samples = new List<TimeSpan>();
        int drawables = 0;
        bool overview = zoom < HistoryGlobalMetrics.OverviewBelowZoom;
        double bucket = HistoryGlobalMetrics.OverviewBucketPixels / zoom;
        double span = Math.Max(0, bounds.Width - width);

        for (int round = 0; round < 2; round++)
        {
            for (int i = 0; i < PositionsPerZoom; i++)
            {
                double left = bounds.Left + (span * i / PositionsPerZoom);
                long start = Stopwatch.GetTimestamp();

                if (overview)
                {
                    layout.QueryOverview(left, left + width, bucket, list);
                }
                else
                {
                    layout.QueryDetailed(left, left + width, zoom >= HistoryGlobalMetrics.LabelMinZoom, list);
                }

                if (round == 1)
                {
                    samples.Add(Stopwatch.GetElapsedTime(start));
                    drawables = Math.Max(drawables, list.DrawableCount);
                }
            }
        }

        return (samples.Order().ElementAt(samples.Count / 2), samples.Max(), drawables);
    }

    private static double[] HitProbeXs(HistoryGlobalLayout layout)
    {
        HistoryGlobalBounds bounds = layout.GetBounds();
        return Enumerable.Range(0, HitProbes).Select(i => bounds.Left + (bounds.Width * i / HitProbes)).ToArray();
    }

    private static async Task<(HistoryGlobalLayout Layout, HistoryGlobalRefSet Refs)> LoadAsync(RepoContext repo)
    {
        return await HistoryGlobalTestKit.LoadWithRefsAsync(repo, GitTestContext.Shared);
    }

    private static async Task<IReadOnlyList<HistoryCommitHeader>> ReadAllHeadersAsync(RepoContext repo)
    {
        IReadOnlyList<GitObjectId> heads = await HistoryWorktreeHeads.ReadDetachedAsync(repo, CancellationToken.None);
        GitRequest request = repo.ReadRequest([.. HistoryGlobalLoader.Arguments(heads)]) with { Delimiter = GitDelimiter.Nul };
        var parser = new HistoryLogParser(new HistoryTextInterner());
        var headers = new List<HistoryCommitHeader>();

        await foreach (GitRecord record in GitTestContext.Shared.Clients.For(repo).StreamAsync(request, CancellationToken.None))
        {
            HistoryCommitHeader? header = parser.TryParse(record.Span);

            if (header is not null)
            {
                headers.Add(header);
            }
        }

        return headers;
    }

    private static async Task<TimeSpan> FirstFrameAsync(RepoContext repo)
    {
        long start = Stopwatch.GetTimestamp();
        var refService = new RepoRefService(GitTestContext.Shared.Clients);
        RepoRefs refs = await refService.GetRefsAsync(repo, CancellationToken.None);
        HistoryGlobalRefSet set = HistoryGlobalRefSetBuilder.Build(refs, HistoryGlobalRefSetBuilder.TipsOf(refs), id => HistoryGlobalRefSetBuilder.SimplePillsOf(refs, id), []);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(set);
        var loader = new HistoryGlobalLoader(GitTestContext.Shared.Clients);
        using var cancel = new CancellationTokenSource();
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        layout.Changed += (_, _) => first.TrySetResult();
        Task load = loader.LoadAsync(repo, layout, HistoryGlobalStashPlan.Empty, cancel.Token);

        await first.Task;
        var list = new HistoryGlobalDrawList();
        layout.QueryDetailed(layout.GetBounds().Left, layout.GetBounds().Right, true, list);
        TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
        Assert.True(list.Nodes.Length >= FirstFrameMinRows);
        await cancel.CancelAsync();

        try
        {
            await load;
        }
        catch (OperationCanceledException)
        {
            return elapsed;
        }

        return elapsed;
    }
}
