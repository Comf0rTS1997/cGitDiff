using System.Windows.Media;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.History;

[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalFrameBuilderTests
{
    private const double Width = 1920;
    private const double Height = 1080;
    private const double Dpi = 1;

    private readonly WpfAppFixture wpf;

    public HistoryGlobalFrameBuilderTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task A_pan_inside_a_drawn_chunk_draws_nothing_and_a_pan_into_a_new_chunk_draws_only_that_chunk() => wpf.RunAsync(() =>
    {
        (HistoryGlobalLayout layout, HistoryGlobalFrameBuilder builder, HistoryGlobalCamera camera) = Setup(2000);
        camera.CenterOn(-60000, 100, 1);
        Assert.True(builder.Build(layout, camera, Dpi, false).BuiltCount > 0);

        camera.PanBy(10, 0);
        int small = builder.Build(layout, camera, Dpi, false).BuiltCount;
        camera.PanBy(Width * 0.9, 0);
        int large = builder.Build(layout, camera, Dpi, false).BuiltCount;

        Assert.Equal(0, small);
        Assert.InRange(large, 1, 2);
    });

    [Fact]
    public Task A_zoom_inside_one_detail_level_only_rescales_and_a_zoom_into_another_level_draws_again() => wpf.RunAsync(() =>
    {
        (HistoryGlobalLayout layout, HistoryGlobalFrameBuilder builder, HistoryGlobalCamera camera) = Setup(2000);
        camera.CenterOn(-60000, 100, 1);
        builder.Build(layout, camera, Dpi, false);

        camera.ZoomAt(1.6, Width / 2, Height / 2);
        int sameLevel = builder.Build(layout, camera, Dpi, false).BuiltCount;
        camera.ZoomAt(0.4, Width / 2, Height / 2);
        int otherLevel = builder.Build(layout, camera, Dpi, false).BuiltCount;

        Assert.Equal(0, sameLevel);
        Assert.True(otherLevel > 0);
    });

    [Fact]
    public Task A_new_search_highlight_draws_the_visible_chunks_again() => wpf.RunAsync(() =>
    {
        (HistoryGlobalLayout layout, HistoryGlobalFrameBuilder builder, HistoryGlobalCamera camera) = Setup(2000);
        camera.CenterOn(-60000, 100, 1);
        HistoryGlobalFrame first = builder.Build(layout, camera, Dpi, false);

        layout.ApplySearch(layout.Search("m10", CancellationToken.None));
        HistoryGlobalFrame second = builder.Build(layout, camera, Dpi, false);

        Assert.Equal(first.Visuals.Count, second.BuiltCount);
        Assert.NotEqual(first.Visuals[0], second.Visuals[0]);
    });

    [Fact]
    public Task While_the_history_is_still_streaming_only_the_chunks_at_the_frontier_are_drawn_again() => wpf.RunAsync(() =>
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(3000, 5, 7);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(headers, tips));
        HistoryGlobalFrameBuilder builder = NewBuilder();
        var camera = new HistoryGlobalCamera();
        camera.SetViewport(Width, Height);
        layout.Append(headers.Take(1500).ToArray());
        camera.CenterOn(-5000, 100, 1);
        builder.Build(layout, camera, Dpi, false);

        layout.Append(headers.Skip(1500).Take(500).ToArray());
        int newerChunks = builder.Build(layout, camera, Dpi, false).BuiltCount;

        Assert.Equal(0, newerChunks);

        camera.CenterOn(layout.GetBounds().Left + 400, 100, 1);
        builder.Build(layout, camera, Dpi, false);
        layout.Append(headers.Skip(2000).Take(500).ToArray());
        int frontier = builder.Build(layout, camera, Dpi, false).BuiltCount;

        Assert.True(frontier > 0);
    });

    [Fact]
    public Task A_reload_to_another_layout_draws_the_chunks_again_instead_of_serving_the_ones_of_the_old_layout() => wpf.RunAsync(() =>
    {
        (HistoryGlobalLayout first, HistoryGlobalFrameBuilder builder, HistoryGlobalCamera camera) = Setup(1500);
        (IReadOnlyList<HistoryCommitHeader> otherHeaders, IReadOnlyList<GitObjectId> otherTips) = HistoryGlobalTestKit.Synthetic(1500, 99, 3);
        using HistoryGlobalLayout second = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(otherHeaders, otherTips));
        HistoryGlobalTestKit.AppendInBatches(second, otherHeaders, 500);
        camera.CenterOn(-5000, 100, 1);
        HistoryGlobalFrame fromFirst = builder.Build(first, camera, Dpi, false);

        HistoryGlobalFrame fromSecond = builder.Build(second, camera, Dpi, false);

        Assert.Equal(fromFirst.Visuals.Count, fromSecond.BuiltCount);
        Assert.DoesNotContain(fromSecond.Visuals, visual => fromFirst.Visuals.Contains(visual));
        Assert.Equal(0, builder.Build(second, camera, Dpi, false).BuiltCount);
        first.Dispose();
    });

    [Fact]
    public Task A_change_of_the_screen_scale_draws_the_chunks_again_because_glyph_runs_depend_on_it() => wpf.RunAsync(() =>
    {
        (HistoryGlobalLayout layout, HistoryGlobalFrameBuilder builder, HistoryGlobalCamera camera) = Setup(1500);
        camera.CenterOn(-5000, 100, 1);
        HistoryGlobalFrame sharp = builder.Build(layout, camera, Dpi, false);

        HistoryGlobalFrame zoomedScreen = builder.Build(layout, camera, Dpi * 1.5, false);

        Assert.Equal(sharp.Visuals.Count, zoomedScreen.BuiltCount);
        Assert.Equal(0, builder.Build(layout, camera, Dpi * 1.5, false).BuiltCount);
    });

    [Fact]
    public Task Bisect_pills_are_drawn_in_the_label_strips_and_make_the_chunks_stale_when_they_appear() => wpf.RunAsync(() =>
    {
        (HistoryGlobalLayout layout, HistoryGlobalFrameBuilder builder, HistoryGlobalCamera camera) = Setup(800);
        camera.CenterOn(-8000, 100, 1);
        HistoryGlobalFrame plain = builder.Build(layout, camera, Dpi, false);
        BisectMark[] kinds = [BisectMark.Good, BisectMark.Bad, BisectMark.Skipped, BisectMark.Testing, BisectMark.FirstBad];
        var marks = Enumerable.Range(0, 800).Select(row => layout.IdOf(row)).Select((id, index) => (id, index)).Where(pair => pair.index % 4 == 0).ToDictionary(pair => pair.id, pair => kinds[pair.index % kinds.Length]);

        layout.ApplyBisect(id => marks.ContainsKey(id), id => marks.GetValueOrDefault(id, BisectMark.None));
        camera.CenterOn(-8000, 100, 1);
        HistoryGlobalFrame withPills = builder.Build(layout, camera, Dpi, false);

        Assert.Equal(plain.Visuals.Count, withPills.BuiltCount);
        Assert.NotEmpty(withPills.Visuals);
    });

    [Fact]
    public Task The_cache_never_holds_more_chunks_than_its_budget_however_far_the_map_is_panned() => wpf.RunAsync(() =>
    {
        (HistoryGlobalLayout layout, HistoryGlobalFrameBuilder builder, HistoryGlobalCamera camera) = Setup(6000);
        HistoryGlobalBounds bounds = layout.GetBounds();
        camera.CenterOn(bounds.Right, 100, 1);

        for (int step = 0; step < 400; step++)
        {
            camera.PanBy(Width, 0);
            builder.Build(layout, camera, Dpi, true);
        }

        Assert.True(builder.CachedCount <= HistoryGlobalFrameBuilder.MaxCachedChunks);
    });

    [Fact]
    public Task The_overview_of_a_whole_map_draws_in_a_few_chunks_with_at_most_the_drawable_budget() => wpf.RunAsync(() =>
    {
        (HistoryGlobalLayout layout, HistoryGlobalFrameBuilder builder, HistoryGlobalCamera camera) = Setup(6000);
        camera.SetBounds(layout.GetBounds());

        camera.Fit();
        HistoryGlobalFrame frame = builder.Build(layout, camera, Dpi, false);

        Assert.InRange(frame.Visuals.Count, 1, 6);
        Assert.True(HistoryGlobalLod.For(camera.Zoom).Mode == HistoryGlobalLodMode.Overview);
    });

    [Fact]
    public Task Labels_are_measured_and_drawn_with_glyph_runs_and_the_widths_agree_with_the_layout() => wpf.RunAsync(() =>
    {
        var text = new HistoryGlobalGlyphText(11);
        var pill = new HistoryGlobalPill(HistoryGlobalPillKind.Tag, "feature/some-branch", "feature/some-branch", "tip");

        double measured = text.Measure(pill.Text);
        double width = HistoryGlobalPillMetrics.WidthOf(pill, text);
        GlyphRun? run = text.CreateText(pill.Text, 0, 0, 1);

        Assert.True(measured > pill.Text.Length);
        Assert.Equal(measured + HistoryGlobalMetrics.PillTextPadding + HistoryGlobalMetrics.PillIconWidth, width, 6);
        Assert.NotNull(run);
        Assert.Equal(measured, run!.AdvanceWidths.Sum(), 6);
        Assert.True(text.Fit(new string('x', 200), 80).EndsWith('…'));
    });

    private static (HistoryGlobalLayout Layout, HistoryGlobalFrameBuilder Builder, HistoryGlobalCamera Camera) Setup(int mainCommits)
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(mainCommits, 5, 7);
        HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(headers, tips));
        HistoryGlobalTestKit.AppendInBatches(layout, headers, 500);
        var camera = new HistoryGlobalCamera();
        camera.SetViewport(Width, Height);
        camera.SetBounds(layout.GetBounds());
        return (layout, NewBuilder(), camera);
    }

    private static HistoryGlobalFrameBuilder NewBuilder()
    {
        return new HistoryGlobalFrameBuilder(new HistoryGlobalChunkRenderer(HistoryGlobalTestPalette.Create(), new HistoryGlobalGlyphText(11)));
    }
}
