using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryGlobalLayoutTests
{
    private const int BatchSize = 37;
    private const double Wide = 1_000_000;

    [Fact]
    public void Columns_grow_to_the_left_with_age_and_keep_a_column_between_neighbours()
    {
        IReadOnlyList<HistoryCommitHeader> headers = HistoryGlobalTestKit.Linear(200);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);

        HistoryGlobalTestKit.AppendInBatches(layout, headers, BatchSize);

        Assert.Equal(200, layout.RowCount);
        double previous = double.PositiveInfinity;

        for (int row = 0; row < layout.RowCount; row++)
        {
            Assert.True(layout.TryGetPosition(row, out double x, out double y));
            Assert.True(previous - x >= HistoryGlobalMetrics.ColumnWidth, $"Row {row} sits too close to its newer neighbour.");
            Assert.Equal(HistoryGlobalMetrics.PaddingTop, y);
            previous = x;
        }
    }

    [Fact]
    public void A_later_batch_never_moves_a_row_that_was_already_placed()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(400, 7, 5);
        HistoryGlobalRefSet refs = HistoryGlobalTestKit.RefsOfSynthetic(headers, tips);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
        layout.Append(headers.Take(300).ToArray());
        double[] before = PositionsOf(layout);

        layout.Append(headers.Skip(300).ToArray());
        double[] after = PositionsOf(layout);

        Assert.True(after.Length > before.Length);
        Assert.Equal(before, after.Take(before.Length).ToArray());
    }

    [Fact]
    public void Streaming_in_batches_gives_the_same_picture_as_one_big_append()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(300, 11, 4);
        HistoryGlobalRefSet refs = HistoryGlobalTestKit.RefsOfSynthetic(headers, tips);
        using HistoryGlobalLayout streamed = HistoryGlobalTestKit.NewLayout(refs);
        using HistoryGlobalLayout whole = HistoryGlobalTestKit.NewLayout(refs);

        HistoryGlobalTestKit.AppendInBatches(streamed, headers, BatchSize);
        HistoryGlobalTestKit.AppendInBatches(whole, headers, headers.Count);

        Assert.Equal(PositionsOf(whole), PositionsOf(streamed));
    }

    [Fact]
    public void The_viewport_query_returns_exactly_the_nodes_inside_the_range()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(500, 3, 6);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(headers, tips));
        HistoryGlobalTestKit.AppendInBatches(layout, headers, BatchSize);
        HistoryGlobalBounds bounds = layout.GetBounds();
        double left = bounds.Left + (bounds.Width * 0.3);
        double right = bounds.Left + (bounds.Width * 0.45);
        var list = new HistoryGlobalDrawList();

        layout.QueryDetailed(left, right, true, list);

        double pad = HistoryGlobalMetrics.ColumnWidth + HistoryGlobalMetrics.NodeRadius;
        int expected = Enumerable.Range(0, layout.RowCount).Count(row =>
        {
            layout.TryGetPosition(row, out double x, out _);
            return x >= left - pad && x <= right + pad;
        });

        Assert.Equal(expected, list.Nodes.Length);
        Assert.All(list.Nodes.ToArray(), node => Assert.InRange(node.X, left - pad, right + pad));
    }

    [Fact]
    public void An_edge_from_a_child_beyond_the_range_to_a_parent_inside_it_is_still_returned()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(600, 5, 7);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(headers, tips));
        HistoryGlobalTestKit.AppendInBatches(layout, headers, BatchSize);
        HistoryGlobalBounds bounds = layout.GetBounds();
        var narrow = new HistoryGlobalDrawList();
        var all = new HistoryGlobalDrawList();
        double left = bounds.Left + (bounds.Width * 0.5);
        double right = left + 400;

        layout.QueryDetailed(left, right, false, narrow);
        layout.QueryDetailed(bounds.Left - Wide, bounds.Right + Wide, false, all);

        foreach (HistoryGlobalEdgeDraw edge in all.Edges)
        {
            bool crosses = edge.ChildX >= left && edge.ParentX <= right;

            if (crosses)
            {
                Assert.Contains(narrow.Edges.ToArray(), found => found.ChildX == edge.ChildX && found.ParentX == edge.ParentX && found.TravelY == edge.TravelY);
            }
        }
    }

    [Fact]
    public void Labels_never_overlap_another_label_a_node_or_an_edge()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(700, 21, 3);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(headers, tips));
        HistoryGlobalTestKit.AppendInBatches(layout, headers, BatchSize);
        HistoryGlobalBounds bounds = layout.GetBounds();
        var list = new HistoryGlobalDrawList();

        layout.QueryDetailed(bounds.Left - HistoryGlobalMetrics.Padding, bounds.Right + HistoryGlobalMetrics.Padding, true, list);

        Assert.True(list.Labels.Length > 50, "The graph should carry many labels.");
        HistoryGlobalOverlapChecker.AssertNoOverlap(list);
    }

    [Fact]
    public void Labels_never_overlap_when_the_layout_is_built_one_batch_at_a_time_and_queried_in_between()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(500, 33, 4);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(headers, tips));
        var list = new HistoryGlobalDrawList();

        for (int start = 0; start < headers.Count; start += 60)
        {
            layout.Append(headers.Skip(start).Take(60).ToArray());
            HistoryGlobalBounds bounds = layout.GetBounds();
            layout.QueryDetailed(bounds.Left - HistoryGlobalMetrics.Padding, bounds.Right + HistoryGlobalMetrics.Padding, true, list);
            HistoryGlobalOverlapChecker.AssertNoOverlap(list);
        }
    }

    [Fact]
    public void A_merge_commit_has_one_edge_per_parent_and_each_edge_ends_at_a_stored_parent()
    {
        var graph = new HistoryTestGraph();
        graph.Add("merge", "main2", "side1").Add("side1", "base").Add("main2", "base").Add("base");
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);
        HistoryGlobalTestKit.AppendInBatches(layout, graph.Commits, 10);
        var list = new HistoryGlobalDrawList();

        layout.QueryDetailed(-Wide, Wide, false, list);

        Assert.Equal(4, list.Nodes.Length);
        Assert.Equal(4, list.Edges.Length);
        Assert.All(list.Edges.ToArray(), edge => Assert.False(edge.IsCut));
    }

    [Fact]
    public void Hit_testing_finds_the_node_under_a_point_and_nothing_between_nodes()
    {
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);
        HistoryGlobalTestKit.AppendInBatches(layout, HistoryGlobalTestKit.Linear(50), BatchSize);
        layout.TryGetPosition(10, out double x, out double y);

        HistoryGlobalHit hit = layout.HitTest(x + 2, y - 1, HistoryGlobalMetrics.HitRadiusSlack, true);
        HistoryGlobalHit miss = layout.HitTest(x - (HistoryGlobalMetrics.ColumnWidth / 2), y, 0, true);

        Assert.Equal(HistoryGlobalHitKind.Node, hit.Kind);
        Assert.Equal(10, hit.Row);
        Assert.Equal(HistoryGlobalHitKind.None, miss.Kind);
    }

    [Fact]
    public void A_pill_is_hit_only_while_the_labels_are_drawn()
    {
        IReadOnlyList<HistoryCommitHeader> headers = HistoryGlobalTestKit.Linear(5);
        HistoryGlobalRefSet refs = HistoryGlobalTestKit.RefsOf(headers[0].Id, headers[0].Id, (headers[0].Id, "main"));
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
        HistoryGlobalTestKit.AppendInBatches(layout, headers, BatchSize);
        (double x, double y)? point = HistoryGlobalTestKit.FindPillPoint(layout, 0);
        Assert.NotNull(point);

        HistoryGlobalHit shown = layout.HitTest(point.Value.x, point.Value.y, HistoryGlobalMetrics.HitRadiusSlack, true);
        HistoryGlobalHit hidden = layout.HitTest(point.Value.x, point.Value.y, HistoryGlobalMetrics.HitRadiusSlack, false);

        Assert.Equal(HistoryGlobalHitKind.Pill, shown.Kind);
        Assert.Equal("main", shown.Pill!.Text);
        Assert.NotEqual(HistoryGlobalHitKind.Pill, hidden.Kind);
    }

    [Fact]
    public void Neighbours_step_to_older_and_newer_commits_and_stop_at_the_ends()
    {
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);
        HistoryGlobalTestKit.AppendInBatches(layout, HistoryGlobalTestKit.Linear(5), BatchSize);

        Assert.Equal(3, layout.FindNeighbor(2, HistoryGlobalDirection.Older));
        Assert.Equal(1, layout.FindNeighbor(2, HistoryGlobalDirection.Newer));
        Assert.Equal(-1, layout.FindNeighbor(0, HistoryGlobalDirection.Newer));
        Assert.Equal(-1, layout.FindNeighbor(4, HistoryGlobalDirection.Older));
        Assert.Equal(-1, layout.FindNeighbor(2, HistoryGlobalDirection.LaneBelow));
    }

    private static double[] PositionsOf(HistoryGlobalLayout layout)
    {
        var positions = new double[layout.RowCount];

        for (int row = 0; row < positions.Length; row++)
        {
            layout.TryGetPosition(row, out positions[row], out _);
        }

        return positions;
    }
}
