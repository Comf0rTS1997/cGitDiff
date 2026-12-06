using System.Windows;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Support;
using static cGitDiff.Tests.History.HistoryGlobalReplayRenderKit;

namespace cGitDiff.Tests.History;

/// <summary>R7 and R12: what the Global map draws and what it lets the pointer hit while a replay shows only part of the history.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalReplayRenderTests
{
    private const int MainCommits = 300;
    private const int LinearCommits = 300;
    private const int LongEdgeCommits = 120;
    private const int InterleavedLength = 300;
    private const int LongEdgeRows = 2300;
    private const int InterleavedRows = 1200;
    private const int OverviewCommits = 3000;
    private const double WideSlack = 80;
    private const int PoppingNodes = 3;
    private readonly WpfAppFixture wpf;

    public HistoryGlobalReplayRenderTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Theory]
    [InlineData(Dpi)]
    [InlineData(ScaledDpi)]
    public Task Only_the_nodes_of_revealed_rows_are_drawn_and_the_rest_leave_no_shape(double dpi) => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(MainCommits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        HistoryGlobalCamera camera = CameraOver(layout, ViewportWidth, ViewportHeight);
        int count = plan.Count / 2;
        layout.TryGetPosition(plan.RowAt(count), out double frontierX, out _);
        camera.CenterOn(frontierX, layout.GetBounds().Height / 2, PlainZoom);

        DrawingRecording drawing = Record(NewBuilder().Build(layout, camera, dpi, false, Showing(plan, count)));

        int[] inView = [.. RowsInView(layout, camera)];
        Assert.Contains(inView, row => plan.RankOf(row) < count);
        Assert.Contains(inView, row => plan.RankOf(row) >= count);
        Assert.All(inView, row => Assert.Equal(plan.RankOf(row) < count, DrawsNodeAt(drawing, layout, row)));
    });

    [Fact]
    public Task A_chunk_is_empty_up_to_its_lowest_rank_and_complete_from_above_its_highest_and_then_never_drawn_again() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = LayoutOf(HistoryGlobalTestKit.Linear(LinearCommits));
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        HistoryGlobalFrameBuilder builder = NewBuilder();
        HistoryGlobalCamera camera = CameraOnChunk(layout, PlainZoom, -2);
        (double left, double right) = HistoryGlobalLod.For(PlainZoom).ChunkBounds(-2);
        int[] ranks = RanksIn(layout, plan, left, right, false);
        int lowest = ranks[0];
        int highest = ranks[^1];

        HistoryGlobalFrame empty = builder.Build(layout, camera, Dpi, false, Showing(plan, lowest));
        HistoryGlobalFrame first = builder.Build(layout, camera, Dpi, false, Showing(plan, lowest + 1));
        HistoryGlobalFrame partial = builder.Build(layout, camera, Dpi, false, Showing(plan, highest));
        HistoryGlobalFrame whole = builder.Build(layout, camera, Dpi, false, Showing(plan, highest + 1));
        HistoryGlobalFrame later = builder.Build(layout, camera, Dpi, false, Showing(plan, highest + 1 + LinearCommits / 4));

        Assert.Empty(empty.Visuals);
        Assert.Single(first.Visuals);
        Assert.Single(partial.Visuals);
        Assert.Equal(1, whole.BuiltCount);
        Assert.Equal(0, later.BuiltCount);
        Assert.Same(whole.Visuals[0], later.Visuals[0]);
    });

    [Fact]
    public Task A_chunk_is_drawn_again_only_when_a_reveal_adds_one_of_its_rows() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = LayoutOf(InterleavedHistory(InterleavedLength));
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        HistoryGlobalFrameBuilder builder = NewBuilder();
        HistoryGlobalCamera camera = CameraOnChunk(layout, PlainZoom, -2);
        (double left, double right) = HistoryGlobalLod.For(PlainZoom).ChunkBounds(-2);
        int[] ranks = RanksIn(layout, plan, left, right, false);
        int gap = Enumerable.Range(0, ranks.Length - 1).First(index => ranks[index + 1] > ranks[index] + 1);
        builder.Build(layout, camera, Dpi, false, Showing(plan, ranks[gap] + 1));

        HistoryGlobalFrame sameRows = builder.Build(layout, camera, Dpi, false, Showing(plan, ranks[gap + 1]));
        HistoryGlobalFrame oneMore = builder.Build(layout, camera, Dpi, false, Showing(plan, ranks[gap + 1] + 1));

        Assert.Equal(0, sameRows.BuiltCount);
        Assert.Equal(1, oneMore.BuiltCount);
    });

    [Fact]
    public Task A_long_edge_appears_only_when_its_child_is_revealed() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = LayoutOf(LongEdgeHistory(LongEdgeCommits));
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        layout.TryGetRow(HistoryTestGraph.IdOf("side"), out int sideRow);
        layout.TryGetRow(HistoryTestGraph.IdOf("root"), out int rootRow);
        layout.TryGetPosition(rootRow, out double rootX, out _);
        HistoryGlobalCamera camera = CameraOver(layout, NarrowWidth, NarrowHeight);
        camera.CenterOn(rootX, layout.GetBounds().Height / 2, PlainZoom);
        HistoryGlobalFrameBuilder builder = NewBuilder();
        int sideRank = plan.RankOf(sideRow);

        DrawingRecording hidden = Record(builder.Build(layout, camera, Dpi, false, Showing(plan, sideRank)));
        DrawingRecording shown = Record(builder.Build(layout, camera, Dpi, false, Showing(plan, sideRank + 1)));

        Assert.Equal(0, LineExtent(hidden).Height);
        Assert.True(LineExtent(shown).Height > 0, "The edge from the side commit to the root is missing once its child is revealed.");
    });

    [Fact]
    public Task A_long_edge_enters_the_query_of_a_far_chunk_only_with_its_child() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = LayoutOf(LongEdgeHistory(LongEdgeCommits));
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        layout.TryGetRow(HistoryTestGraph.IdOf("side"), out int sideRow);
        layout.TryGetPosition(layout.RowCount - 1, out double rootX, out _);
        var list = new HistoryGlobalDrawList();

        layout.QueryDetailed(rootX - EdgePad, rootX + EdgePad, false, Showing(plan, plan.RankOf(sideRow)), list);
        bool hiddenHasEdge = list.Edges.ToArray().Any(edge => edge.ChildRow == sideRow);
        layout.QueryDetailed(rootX - EdgePad, rootX + EdgePad, false, Showing(plan, plan.RankOf(sideRow) + 1), list);
        bool shownHasEdge = list.Edges.ToArray().Any(edge => edge.ChildRow == sideRow);

        Assert.False(hiddenHasEdge);
        Assert.True(shownHasEdge);
    });

    [Fact]
    public Task A_query_holds_no_node_edge_or_label_of_an_unrevealed_row() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(MainCommits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        HistoryGlobalRevealFilter reveal = Showing(plan, plan.Count / 3);
        var list = new HistoryGlobalDrawList();
        HistoryGlobalBounds bounds = layout.GetBounds();

        layout.QueryDetailed(bounds.Left, bounds.Right, true, reveal, list);

        Assert.NotEmpty(list.Nodes.ToArray());
        Assert.NotEmpty(list.Labels.ToArray());
        Assert.All(list.Nodes.ToArray(), node => Assert.True(plan.RankOf(node.Row) < plan.Count / 3));
        Assert.All(list.Edges.ToArray(), edge => Assert.True(plan.RankOf(edge.ChildRow) < plan.Count / 3));
        Assert.All(list.Labels.ToArray(), label => Assert.True(plan.RankOf(label.Row) < plan.Count / 3));
    });

    [Theory]
    [InlineData(Dpi)]
    [InlineData(ScaledDpi)]
    public Task Pills_are_drawn_only_for_revealed_rows_and_all_of_them_once_everything_is_revealed(double dpi) => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(MainCommits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        HistoryGlobalFrameBuilder builder = NewBuilder();
        HistoryGlobalCamera camera = CameraOver(layout, ViewportWidth, ViewportHeight);
        layout.TryGetPosition(plan.RowAt(plan.Count / 2), out double frontierX, out _);
        camera.CenterOn(frontierX, layout.GetBounds().Height / 2, 1);

        int none = TextCount(Record(builder.Build(layout, camera, dpi, false, Showing(plan, 1))));
        int some = TextCount(Record(builder.Build(layout, camera, dpi, false, Showing(plan, plan.Count / 2))));
        int all = TextCount(Record(builder.Build(layout, camera, dpi, false, Showing(plan, plan.Count))));

        Assert.True(none < some, $"{none} texts with one commit, {some} with half.");
        Assert.True(some < all, $"{some} texts with half, {all} with all.");
    });

    [Fact]
    public Task A_search_leaves_no_highlight_and_no_dimming_in_a_replay_that_shows_everything() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(MainCommits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        HistoryGlobalCamera camera = CameraOver(layout, ViewportWidth, ViewportHeight);
        camera.CenterOn(layout.GetBounds().Left + (ViewportWidth / 2), layout.GetBounds().Height / 2, 1);
        HistoryGlobalRevealFilter everything = Showing(plan, plan.Count);
        string[] before = Record(NewBuilder().Build(layout, camera, Dpi, false, everything)).Signature.ToArray();

        string subject = layout.Describe(RowsInView(layout, camera).First())!.Subject;
        layout.ApplySearch(layout.Search(subject, CancellationToken.None));
        string[] during = Record(NewBuilder().Build(layout, camera, Dpi, false, everything)).Signature.ToArray();
        string[] plain = Record(NewBuilder().Build(layout, camera, Dpi, false)).Signature.ToArray();

        Assert.Equal(before, during);
        Assert.NotEqual(before, plain);
    });

    [Fact]
    public Task Quitting_serves_the_cached_full_map_again_with_the_same_drawings() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(MainCommits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        HistoryGlobalFrameBuilder builder = NewBuilder();
        HistoryGlobalCamera camera = CameraOver(layout, ViewportWidth, ViewportHeight);
        camera.CenterOn(layout.GetBounds().Left + (ViewportWidth / 2), layout.GetBounds().Height / 2, 1);
        HistoryGlobalFrame before = builder.Build(layout, camera, Dpi, false);
        string[] signature = Record(before).Signature.ToArray();

        builder.Build(layout, camera, Dpi, false, Showing(plan, plan.Count / 2));
        Assert.True(builder.ReplayChunkCount > 0);
        HistoryGlobalFrame after = builder.Build(layout, camera, Dpi, false);

        Assert.Equal(0, after.BuiltCount);
        Assert.Equal(0, builder.ReplayChunkCount);
        Assert.Equal(before.Visuals, after.Visuals);
        Assert.Equal(signature, Record(after).Signature.ToArray());
    });

    [Fact]
    public Task The_zoomed_out_map_draws_only_the_lane_runs_of_revealed_rows() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(OverviewCommits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        HistoryGlobalBounds bounds = layout.GetBounds();
        HistoryGlobalCamera camera = CameraOver(layout, ViewportWidth, ViewportHeight);
        camera.CenterOn((bounds.Left + bounds.Right) / 2, bounds.Height / 2, OverviewZoom);
        HistoryGlobalFrameBuilder builder = NewBuilder();
        layout.TryGetPosition(plan.RowAt(plan.Count / 2), out double frontierX, out _);

        Rect everything = LineExtent(Record(builder.Build(layout, camera, Dpi, false, Showing(plan, plan.Count))));
        Rect half = LineExtent(Record(builder.Build(layout, camera, Dpi, false, Showing(plan, plan.Count / 2))));

        double bucket = HistoryGlobalLod.For(OverviewZoom).OverviewBucketWidth;
        Assert.True(half.Right <= frontierX + (2 * bucket), $"The runs reach x {half.Right} but the frontier is at {frontierX}.");
        Assert.True(everything.Right > half.Right + (HistoryGlobalMetrics.ColumnWidth * 10), "The full replay should reach well past the half.");
        Assert.Equal(everything.Left, half.Left, bucket * 2);
    });

    [Theory]
    [InlineData(HistoryShape.Branchy)]
    [InlineData(HistoryShape.LongEdge)]
    [InlineData(HistoryShape.Interleaved)]
    public Task The_overview_of_a_replay_that_shows_everything_has_the_runs_of_the_plain_overview(HistoryShape shape) => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = shape switch
        {
            HistoryShape.Branchy => SyntheticLayout(OverviewCommits),
            HistoryShape.LongEdge => LayoutOf(LongEdgeHistory(LongEdgeRows)),
            _ => LayoutOf(InterleavedHistory(InterleavedRows)),
        };

        HistoryGlobalReplayPlan plan = PlanOf(layout);
        HistoryGlobalBounds bounds = layout.GetBounds();
        double bucket = HistoryGlobalLod.For(OverviewZoom).OverviewBucketWidth;
        var plain = new HistoryGlobalDrawList();
        var replay = new HistoryGlobalDrawList();

        layout.QueryOverview(bounds.Left, bounds.Right, bucket, plain);
        layout.QueryOverview(bounds.Left, bounds.Right, bucket, Showing(plan, plan.Count), replay);

        Assert.NotEmpty(plain.Runs.ToArray());
        Assert.Equal(plain.Runs.ToArray().Order(RunOrder.Instance), replay.Runs.ToArray().Order(RunOrder.Instance));
    });

    [Fact]
    public Task A_hit_never_lands_on_an_unrevealed_node_and_a_revealed_neighbour_in_reach_still_wins() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(MainCommits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        int count = plan.Count / 2;
        HistoryGlobalRevealFilter reveal = Showing(plan, count);
        int unrevealed = plan.RowAt(count);
        layout.TryGetPosition(unrevealed, out double x, out double y);

        HistoryGlobalHit plain = layout.HitTest(x, y, 0, false);
        HistoryGlobalHit exact = layout.HitTest(x, y, 0, false, reveal);
        HistoryGlobalHit wide = layout.HitTest(x, y, WideSlack, false, reveal);

        Assert.Equal(unrevealed, plain.Row);
        Assert.Equal(HistoryGlobalHitKind.None, exact.Kind);
        Assert.Equal(HistoryGlobalHitKind.Node, wide.Kind);
        Assert.True(plan.RankOf(wide.Row) < count);
    });

    [Fact]
    public Task A_pill_of_an_unrevealed_row_cannot_be_hit() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(MainCommits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        HistoryGlobalLabelDraw[] labels = LabelsOf(layout);
        HistoryGlobalLabelDraw late = labels.MaxBy(label => plan.RankOf(label.Row));
        (double X, double Y)? point = HistoryGlobalTestKit.FindPillPoint(layout, late.Row);
        Assert.NotNull(point);
        int rank = plan.RankOf(late.Row);

        HistoryGlobalHit shown = layout.HitTest(point.Value.X, point.Value.Y, 0, true, Showing(plan, rank + 1));
        HistoryGlobalHit hidden = layout.HitTest(point.Value.X, point.Value.Y, 0, true, Showing(plan, rank));

        Assert.Equal(HistoryGlobalHitKind.Pill, shown.Kind);
        Assert.NotEqual(HistoryGlobalHitKind.Pill, hidden.Kind);
    });

    [Fact]
    public Task A_filter_that_shows_everything_changes_nothing_but_the_search_marks() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(MainCommits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        var plain = new HistoryGlobalDrawList();
        var filtered = new HistoryGlobalDrawList();
        HistoryGlobalBounds bounds = layout.GetBounds();

        layout.QueryDetailed(bounds.Left, bounds.Right, true, plain);
        layout.QueryDetailed(bounds.Left, bounds.Right, true, Showing(plan, plan.Count), filtered);

        Assert.Equal(plain.Nodes.ToArray(), filtered.Nodes.ToArray());
        Assert.Equal(plain.Edges.ToArray(), filtered.Edges.ToArray());
        Assert.Equal(plain.Labels.Length, filtered.Labels.Length);
    });

    [Fact]
    public Task A_node_can_stay_out_while_its_edge_is_already_drawn() => wpf.RunAsync(() =>
    {
        using HistoryGlobalLayout layout = SyntheticLayout(MainCommits);
        HistoryGlobalReplayPlan plan = PlanOf(layout);
        int count = plan.Count / 2;
        var filter = new HistoryGlobalRevealFilter(plan, count, count - PoppingNodes);
        var list = new HistoryGlobalDrawList();
        HistoryGlobalBounds bounds = layout.GetBounds();

        layout.QueryDetailed(bounds.Left, bounds.Right, false, filter, list);

        int[] poppingRows = [.. Enumerable.Range(count - PoppingNodes, PoppingNodes).Select(plan.RowAt)];
        Assert.DoesNotContain(list.Nodes.ToArray(), node => poppingRows.Contains(node.Row));
        Assert.All(poppingRows, row => Assert.Contains(list.Edges.ToArray(), edge => edge.ChildRow == row));
        Assert.True(filter.ShowsRow(poppingRows[0]));
        Assert.False(filter.ShowsNode(poppingRows[0]));
    });

    public enum HistoryShape
    {
        Branchy,
        LongEdge,
        Interleaved,
    }

    private sealed class RunOrder : IComparer<HistoryGlobalRunDraw>
    {
        public static RunOrder Instance { get; } = new();

        public int Compare(HistoryGlobalRunDraw first, HistoryGlobalRunDraw second)
        {
            int byLane = first.Y.CompareTo(second.Y);
            return byLane != 0 ? byLane : first.X0.CompareTo(second.X0);
        }
    }

    private static HistoryGlobalLabelDraw[] LabelsOf(HistoryGlobalLayout layout)
    {
        var list = new HistoryGlobalDrawList();
        HistoryGlobalBounds bounds = layout.GetBounds();
        layout.QueryDetailed(bounds.Left, bounds.Right, true, list);
        return list.Labels.ToArray();
    }
}
