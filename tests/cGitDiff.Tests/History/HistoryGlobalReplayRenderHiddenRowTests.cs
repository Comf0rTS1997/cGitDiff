using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Support;
using static cGitDiff.Tests.History.HistoryGlobalReplayRenderKit;

namespace cGitDiff.Tests.History;

/// <summary>R1 of the review: a row the map hides, such as the uncommitted node of a clean worktree, never gets a pop, whenever it turns hidden.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalReplayRenderHiddenRowTests
{
    private const double CanvasWidth = 1200;
    private const double CanvasHeight = 800;
    private const int PumpedCommits = 200;
    private const int PumpedSeed = 5;
    private const int PumpedBranchEvery = 7;
    private static readonly HistoryGlobalUncommitted Changes = new(3, 1, 2, 0);
    private readonly WpfAppFixture wpf;

    public HistoryGlobalReplayRenderHiddenRowTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public void A_hidden_row_has_no_node_look_and_gets_one_while_it_is_shown()
    {
        using HistoryGlobalLayout layout = LayoutWithUncommittedSlot();
        int row = layout.UncommittedRow;

        bool hidden = layout.TryGetNodeLook(row, out _, out _, out _, out _);
        layout.SetUncommitted(Changes);
        bool shown = layout.TryGetNodeLook(row, out _, out _, out HistoryGlobalNodeClass shownClass, out _);
        layout.SetUncommitted(HistoryGlobalUncommitted.None);
        bool hiddenAgain = layout.TryGetNodeLook(row, out _, out _, out _, out _);

        Assert.True(row >= 0);
        Assert.False(hidden);
        Assert.True(shown);
        Assert.Equal(HistoryGlobalNodeClass.Uncommitted, shownClass);
        Assert.False(hiddenAgain);
        Assert.True(layout.TryGetNodeLook(layout.HeadRow, out _, out _, out _, out _));
    }

    [Fact]
    public Task No_pop_plays_where_no_node_is_drawn_and_it_plays_once_the_row_is_shown() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        HistoryGlobalLayout layout = host.Model.Layout!;
        layout.SetUncommitted(Changes);
        var canvas = new HistoryGlobalCanvas { Model = host.Model };
        canvas.Measure(new Size(CanvasWidth, CanvasHeight));
        canvas.Arrange(new Rect(0, 0, CanvasWidth, CanvasHeight));
        host.Model.FitAllCommand.Execute(null);
        HistoryGlobalReplayPlan plan = HistoryGlobalReplayPlan.Build(layout, CancellationToken.None);
        int rank = plan.RankOf(layout.UncommittedRow);
        host.Model.ApplyReveal(new HistoryGlobalReveal(plan, rank));
        canvas.RenderAt(TimeSpan.Zero);

        layout.SetUncommitted(HistoryGlobalUncommitted.None);
        host.Model.ApplyReveal(new HistoryGlobalReveal(plan, rank + 1));
        canvas.RenderAt(TimeSpan.Zero);
        int whileHidden = Rings(DrawingRecording.Of(canvas));

        layout.SetUncommitted(Changes);
        canvas.RenderAt(TimeSpan.Zero);
        int whileShown = Rings(DrawingRecording.Of(canvas));

        Assert.Equal(0, whileHidden);
        Assert.Equal(1, whileShown);
    });

    [Fact]
    public Task A_row_the_plan_left_out_is_never_drawn_hit_or_counted_even_when_it_turns_visible() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = PumpedLayout();
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        int row = layout.UncommittedRow;
        layout.SetUncommitted(Changes);
        layout.TryGetPosition(row, out double x, out double y);
        HistoryGlobalRevealFilter everything = Showing(plan, plan.Count);
        HistoryGlobalBounds bounds = layout.GetBounds();
        var list = new HistoryGlobalDrawList();

        layout.QueryDetailed(bounds.Left, bounds.Right, true, everything, list);
        HistoryGlobalHit hit = layout.HitTest(x, y, 0, true, everything);
        (int min, int max) = layout.OverviewRankBounds(bounds.Left, bounds.Right, plan);

        Assert.Equal(HistoryGlobalReplayPlan.NotInPlan, plan.RankOf(row));
        Assert.Equal(layout.RowCount - 1, plan.Count);
        Assert.DoesNotContain(list.Nodes.ToArray(), node => node.Row == row);
        Assert.DoesNotContain(list.Edges.ToArray(), edge => edge.ChildRow == row);
        Assert.DoesNotContain(list.Labels.ToArray(), label => label.Row == row);
        Assert.Equal(HistoryGlobalHitKind.None, hit.Kind);
        Assert.Equal(0, min);
        Assert.Equal(plan.Count - 1, max);
    });

    [Fact]
    public Task A_chunk_that_holds_a_row_outside_the_plan_is_complete_once_every_ranked_row_is_revealed() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = PumpedLayout();
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        layout.SetUncommitted(Changes);
        HistoryGlobalFrameBuilder builder = NewBuilder();
        HistoryGlobalCamera camera = CameraOver(layout, ViewportWidth, ViewportHeight);
        HistoryGlobalBounds bounds = layout.GetBounds();
        camera.CenterOn((bounds.Left + bounds.Right) / 2, bounds.Height / 2, OverviewZoom);

        HistoryGlobalFrame whole = builder.Build(layout, camera, Dpi, false, Showing(plan, plan.Count));
        HistoryGlobalFrame again = builder.Build(layout, camera, Dpi, false, Showing(plan, plan.Count));

        Assert.NotEmpty(whole.Visuals);
        Assert.Equal(0, again.BuiltCount);
        Assert.Equal(whole.Visuals, again.Visuals);
    });

    private static HistoryGlobalLayout PumpedLayout()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(PumpedCommits, PumpedSeed, PumpedBranchEvery);
        HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(headers, tips));
        var pump = new HistoryGlobalPump(layout, HistoryGlobalStashPlan.Empty);

        foreach (HistoryCommitHeader header in headers)
        {
            pump.Add(header);
        }

        pump.Finish();
        return layout;
    }

    private static HistoryGlobalLayout LayoutWithUncommittedSlot()
    {
        var graph = new HistoryTestGraph();
        graph.Add("main1", "main0").Add("main0");
        HistoryGlobalRefSet refs = HistoryGlobalTestKit.RefsOf(HistoryTestGraph.IdOf("main1"), HistoryTestGraph.IdOf("main1"), (HistoryTestGraph.IdOf("main1"), "main"));
        HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
        var pump = new HistoryGlobalPump(layout, HistoryGlobalStashPlan.Empty);
        pump.Add(graph.Commits[0]);
        pump.Add(graph.Commits[1]);
        pump.Finish();
        return layout;
    }

    private static int Rings(DrawingRecording drawing)
    {
        return drawing.Shapes.Count(shape => shape.GeometryType == typeof(EllipseGeometry));
    }
}
