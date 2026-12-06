using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Support;
using cGitDiff.Themes;

namespace cGitDiff.Tests.History;

/// <summary>R7, R8 and R12 on the canvas itself: a real laid-out, never shown canvas over a real map, stepped frame by frame with set frame times.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalReplayRenderCanvasTests
{
    private const double CanvasWidth = 1200;
    private const double CanvasHeight = 800;
    private const int ManyCommits = 45;
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);
    private readonly WpfAppFixture wpf;

    public HistoryGlobalReplayRenderCanvasTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task Unrevealed_nodes_leave_no_shape_and_revealed_ones_are_all_there() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        Rig rig = await OpenAsync(host);
        int count = rig.Plan.Count / 2;
        rig.Show(count);
        rig.Canvas.RenderAt(TimeSpan.Zero);

        rig.Canvas.RenderAt(Frame);

        DrawingRecording drawing = DrawingRecording.Of(rig.Canvas);
        Assert.True(rig.Plan.Count > 0 && rig.Plan.Count <= host.Model.Layout!.RowCount);
        Assert.All(Enumerable.Range(0, rig.Plan.Count), rank => Assert.Equal(rank < count, rig.DrawsNode(drawing, rig.Plan.RowAt(rank))));
    });

    [Fact]
    public Task The_selection_is_not_drawn_in_a_replay_and_the_whole_map_is_back_after_quitting() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        Rig rig = await OpenAsync(host);
        host.Model.Select(host.Model.Layout!.HeadRow);
        rig.Canvas.RenderAt(TimeSpan.Zero);
        DrawingRecording whole = DrawingRecording.Of(rig.Canvas);
        Assert.Equal(1, Rings(whole));

        rig.Show(rig.Plan.Count);
        rig.Canvas.RenderAt(Frame);
        Assert.Equal(0, Rings(DrawingRecording.Of(rig.Canvas)));

        rig.Show(null);
        rig.Canvas.RenderAt(Frame * 2);

        Assert.Equal(whole.Signature, DrawingRecording.Of(rig.Canvas).Signature);
    });

    [Fact]
    public Task Each_newly_revealed_node_pops_with_a_ring_while_the_first_frame_and_a_seek_back_pop_none() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        Rig rig = await OpenAsync(host);
        rig.Show(1);
        rig.Canvas.RenderAt(TimeSpan.Zero);
        Assert.Equal(0, Rings(DrawingRecording.Of(rig.Canvas)));

        rig.Show(4);
        rig.Canvas.RenderAt(TimeSpan.Zero);
        DrawingRecording started = DrawingRecording.Of(rig.Canvas);

        Assert.Equal(3, Rings(started));
        Assert.Equal(3, rig.Canvas.PopCount);
        Assert.False(rig.DrawsNode(started, rig.Plan.RowAt(3)), "A popping node has no size yet at the start of its animation.");
        Assert.True(rig.DrawsNode(started, rig.Plan.RowAt(0)));

        rig.Canvas.RenderAt(HistoryGlobalRevealPops.Duration * 2);
        Assert.Equal(0, rig.Canvas.PopCount);
        Assert.Equal(0, Rings(DrawingRecording.Of(rig.Canvas)));
        Assert.True(rig.DrawsNode(DrawingRecording.Of(rig.Canvas), rig.Plan.RowAt(3)));

        rig.Show(rig.Plan.Count);
        rig.Canvas.RenderAt(HistoryGlobalRevealPops.Duration * 3);
        rig.Show(2);
        rig.Canvas.RenderAt((HistoryGlobalRevealPops.Duration * 3) + Frame);

        Assert.Equal(0, rig.Canvas.PopCount);
        Assert.Equal(0, Rings(DrawingRecording.Of(rig.Canvas)));
    });

    [Fact]
    public Task A_pop_runs_over_the_frames_it_is_stepped_through_and_ends_on_time() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        Rig rig = await OpenAsync(host);
        rig.Show(1);
        rig.Canvas.RenderAt(TimeSpan.Zero);
        rig.Show(3);
        rig.Canvas.RenderAt(Frame);

        rig.Canvas.RenderPendingAt(Frame + (HistoryGlobalRevealPops.Duration / 2));
        Assert.Equal(2, rig.Canvas.PopCount);

        rig.Canvas.RenderPendingAt(Frame + HistoryGlobalRevealPops.Duration);
        Assert.Equal(0, rig.Canvas.PopCount);
    });

    [Fact]
    public Task At_most_the_pop_limit_of_the_newest_nodes_pop_when_many_are_revealed_in_one_frame() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = ManyCommitsRepo();
        using var host = new HistoryGlobalTestHost(repo);
        Rig rig = await OpenAsync(host);
        rig.Show(1);
        rig.Canvas.RenderAt(TimeSpan.Zero);

        rig.Show(rig.Plan.Count);
        rig.Canvas.RenderAt(Frame);

        DrawingRecording drawing = DrawingRecording.Of(rig.Canvas);
        Assert.True(rig.Plan.Count > HistoryGlobalRevealPops.PopLimit);
        Assert.Equal(HistoryGlobalRevealPops.PopLimit, Rings(drawing));
        Assert.Equal(HistoryGlobalRevealPops.PopLimit, rig.Canvas.PopCount);
    });

    [Fact]
    public Task No_pop_runs_under_reduced_motion_and_the_nodes_show_at_once() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        Rig rig = await OpenAsync(host);
        MotionScope.SetAnimationsOn(rig.Canvas, false);
        rig.Show(1);
        rig.Canvas.RenderAt(TimeSpan.Zero);

        rig.Show(4);
        rig.Canvas.RenderAt(TimeSpan.Zero);

        DrawingRecording drawing = DrawingRecording.Of(rig.Canvas);
        Assert.Equal(0, rig.Canvas.PopCount);
        Assert.Equal(0, Rings(drawing));
        Assert.True(rig.DrawsNode(drawing, rig.Plan.RowAt(3)));
    });

    [Fact]
    public Task A_change_of_the_reveal_is_drawn_by_the_next_pending_frame_without_any_other_invalidation() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        Rig rig = await OpenAsync(host);
        MotionScope.SetAnimationsOn(rig.Canvas, false);
        rig.Canvas.RenderNow();
        rig.Canvas.RenderPendingAt(Frame);
        Assert.True(rig.DrawsNode(DrawingRecording.Of(rig.Canvas), rig.Plan.RowAt(rig.Plan.Count - 1)));

        rig.Show(1);
        rig.Canvas.RenderPendingAt(Frame * 2);

        Assert.False(rig.DrawsNode(DrawingRecording.Of(rig.Canvas), rig.Plan.RowAt(rig.Plan.Count - 1)));
    });

    private static async Task<Rig> OpenAsync(HistoryGlobalTestHost host)
    {
        await host.LoadAsync();
        var canvas = new HistoryGlobalCanvas { Model = host.Model };
        canvas.Measure(new Size(CanvasWidth, CanvasHeight));
        canvas.Arrange(new Rect(0, 0, CanvasWidth, CanvasHeight));
        host.Model.FitAllCommand.Execute(null);
        HistoryGlobalReplayPlan plan = HistoryGlobalReplayPlan.Build(host.Model.Layout!, CancellationToken.None);
        return new Rig(host.Model, canvas, plan);
    }

    private static TempRepo ManyCommitsRepo()
    {
        TempRepo repo = TempRepo.Init();

        for (int i = 0; i < ManyCommits; i++)
        {
            repo.CommitEmpty($"commit {i}");
        }

        return repo;
    }

    private static int Rings(DrawingRecording drawing)
    {
        return drawing.Shapes.Count(shape => shape.GeometryType == typeof(EllipseGeometry));
    }

    private sealed record Rig(HistoryGlobalViewModel Model, HistoryGlobalCanvas Canvas, HistoryGlobalReplayPlan Plan)
    {
        public void Show(int? count)
        {
            Model.ApplyReveal(count is { } shown ? new HistoryGlobalReveal(Plan, shown) : null);
        }

        public bool DrawsNode(DrawingRecording drawing, int row)
        {
            Model.Layout!.TryGetPosition(row, out double x, out double y);
            return drawing.CoverageAt(new Point(Model.Camera.ScreenX(x), Model.Camera.ScreenY(y))) > 0;
        }
    }
}
