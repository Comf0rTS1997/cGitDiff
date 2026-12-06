using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryGraphLayoutTests
{
    private const int RandomCommitCount = 3000;
    private const int RandomSeed = 42;
    private const int ParentWindow = 40;

    private static readonly HistoryGraphLayoutOptions Lanes = HistoryGraphLayoutOptions.Default;

    [Fact]
    public void Linear_history_stays_in_lane_zero()
    {
        HistoryGraphLayout layout = new HistoryTestGraph().Add("c", "b").Add("b", "a").Add("a").Layout(Lanes);

        Assert.Equal(["n0 | O0>0", "n0 | I0>0 O0>0", "n0 | I0>0"], HistoryLayoutDescriber.DescribeAll(layout));
        Assert.Equal(1, layout.LaneCount);
    }

    [Fact]
    public void A_merge_opens_a_lane_for_its_second_parent_and_the_fork_point_joins_them()
    {
        HistoryGraphLayout layout = new HistoryTestGraph().Add("m", "f1", "b1").Add("f1", "r").Add("b1", "r").Add("r").Layout(Lanes);

        Assert.Equal(
            ["n0 | O0>0 O0>1", "n0 | I0>0 T1 O0>0", "n1 | T0 I1>1 O1>1", "n0 | I0>0 I1>0"],
            HistoryLayoutDescriber.DescribeAll(layout));
        Assert.True(layout.GetRow(0).IsMerge);
        Assert.False(layout.GetRow(1).IsMerge);
    }

    [Fact]
    public void Two_tips_on_one_base_run_in_parallel_lanes_until_the_base()
    {
        HistoryGraphLayout layout = new HistoryTestGraph().Add("x", "base").Add("y", "base").Add("base").Layout(Lanes);

        Assert.Equal(["n0 | O0>0", "n1 | T0 O1>1", "n0 | I0>0 I1>0"], HistoryLayoutDescriber.DescribeAll(layout));
    }

    [Fact]
    public void A_criss_cross_merge_draws_the_curve_to_the_lane_that_already_waits_for_the_parent()
    {
        HistoryGraphLayout layout = new HistoryTestGraph()
            .Add("x2", "x1", "y1")
            .Add("y2", "y1", "x1")
            .Add("x1", "b")
            .Add("y1", "b")
            .Add("b")
            .Layout(Lanes);

        Assert.Equal(
            ["n0 | O0>0 O0>1", "n2 | T0 T1 O2>2 O2>0", "n0 | I0>0 T1 T2 O0>0", "n1 | T0 I1>1 I2>1 O1>1", "n0 | I0>0 I1>0"],
            HistoryLayoutDescriber.DescribeAll(layout));
    }

    [Fact]
    public void An_octopus_merge_opens_one_lane_per_extra_parent()
    {
        HistoryGraphLayout layout = new HistoryTestGraph()
            .Add("o", "p1", "p2", "p3")
            .Add("p1", "r")
            .Add("p2", "r")
            .Add("p3", "r")
            .Add("r")
            .Layout(Lanes);

        Assert.Equal(
            ["n0 | O0>0 O0>1 O0>2", "n0 | I0>0 T1 T2 O0>0", "n1 | T0 I1>1 T2 O1>1", "n2 | T0 T1 I2>2 O2>2", "n0 | I0>0 I1>0 I2>0"],
            HistoryLayoutDescriber.DescribeAll(layout));
    }

    [Fact]
    public void A_merge_whose_second_parent_is_already_tracked_curves_into_that_lane()
    {
        HistoryGraphLayout layout = new HistoryTestGraph().Add("t", "x").Add("m", "f", "x").Add("f", "x").Add("x").Layout(Lanes);

        Assert.Equal(
            ["n0 | O0>0", "n1 | T0 O1>1 O1>0", "n1 | T0 I1>1 O1>1", "n0 | I0>0 I1>0"],
            HistoryLayoutDescriber.DescribeAll(layout));
    }

    [Fact]
    public void Many_tips_on_one_base_use_one_lane_each_and_the_base_joins_them_all()
    {
        var graph = new HistoryTestGraph();

        for (int tip = 0; tip < 5; tip++)
        {
            graph.Add($"tip{tip}", "base");
        }

        HistoryGraphLayout layout = graph.Add("base").Layout(Lanes);

        Assert.Equal(5, layout.LaneCount);
        Assert.Equal("n0 | I0>0 I1>0 I2>0 I3>0 I4>0", HistoryLayoutDescriber.Describe(layout, 5));
        Assert.Equal("n4 | T0 T1 T2 T3 O4>4", HistoryLayoutDescriber.Describe(layout, 4));
    }

    [Fact]
    public void A_root_commit_frees_its_lane_for_the_next_tip()
    {
        HistoryGraphLayout layout = new HistoryTestGraph().Add("a").Add("b").Layout(Lanes);

        Assert.Equal(["n0 |", "n0 |"], HistoryLayoutDescriber.DescribeAll(layout));
    }

    [Fact]
    public void A_lane_idle_the_longest_is_cut_when_the_width_cap_is_reached()
    {
        var graph = new HistoryTestGraph();

        for (int tip = 0; tip < 6; tip++)
        {
            graph.Add($"t{tip}", $"p{tip}");
        }

        for (int parent = 0; parent < 6; parent++)
        {
            graph.Add($"p{parent}");
        }

        HistoryGraphLayout layout = graph.Layout(new HistoryGraphLayoutOptions { MaxLanes = 4 });

        Assert.Equal("n0 | E0 T1 T2 T3 O0>0", HistoryLayoutDescriber.Describe(layout, 4));
        Assert.Equal("n1 | T0 E1 T2 T3 O1>1", HistoryLayoutDescriber.Describe(layout, 5));
        Assert.Equal("n2 | T0 T1 E2 T3 R2", HistoryLayoutDescriber.Describe(layout, 6));
        Assert.Equal("n3 | T0 T1 I3>3", HistoryLayoutDescriber.Describe(layout, 9));
        Assert.Equal(4, layout.LaneCount);
        Assert.Equal(3, layout.CutLaneCount);
    }

    [Fact]
    public void A_root_added_after_its_parent_was_laid_out_opens_no_lane_that_never_closes()
    {
        var store = new HistoryCommitStore();
        var layout = new HistoryGraphLayout(Lanes);
        store.Append(new HistoryTestGraph().Add("b", "a").Add("a").Commits.ToArray());
        layout.Extend(store);

        store.Append(new HistoryTestGraph().Add("lost", "a").Add("lost2", "a").Commits.ToArray());
        layout.Extend(store);

        Assert.Equal(["n0 | O0>0", "n0 | I0>0", "n0 | S0", "n0 | S0"], HistoryLayoutDescriber.DescribeAll(layout));
        Assert.Equal(1, layout.LaneCount);
    }

    [Fact]
    public void An_octopus_merge_whose_parents_hold_every_lane_still_gets_a_lane_for_its_own_node()
    {
        const int lanes = 4;
        var graph = new HistoryTestGraph();

        for (int tip = 0; tip < lanes; tip++)
        {
            graph.Add($"t{tip}", $"b{tip}");
        }

        graph.Add("o", "base", "b0", "b1", "b2", "b3");

        for (int branch = 0; branch < lanes; branch++)
        {
            graph.Add($"b{branch}", "base");
        }

        graph.Add("base");

        HistoryGraphLayout layout = graph.Layout(new HistoryGraphLayoutOptions { MaxLanes = lanes });

        Assert.Equal(graph.Commits.Count, layout.RowCount);
        Assert.True(layout.LaneCount <= lanes);
        AssertRowsChain(layout, lanes);
    }

    [Fact]
    public void An_octopus_merge_with_more_parents_than_lanes_draws_the_surplus_as_stubs()
    {
        const int lanes = 4;
        var graph = new HistoryTestGraph();
        string[] parents = Enumerable.Range(0, lanes * 2).Select(index => $"p{index}").ToArray();
        graph.Add("o", parents);

        foreach (string parent in parents)
        {
            graph.Add(parent);
        }

        HistoryGraphLayout layout = graph.Layout(new HistoryGraphLayoutOptions { MaxLanes = lanes });

        Assert.Equal(graph.Commits.Count, layout.RowCount);
        Assert.True(layout.LaneCount <= lanes);
        Assert.Contains(layout.GetRow(0).Segments.ToArray(), segment => segment.Kind == HistoryGraphSegmentKind.CollapsedStart);
        AssertRowsChain(layout, lanes);
    }

    [Fact]
    public void Flat_mode_puts_every_commit_in_lane_zero_without_segments()
    {
        var options = new HistoryGraphLayoutOptions { Mode = HistoryGraphLayoutMode.Flat };
        HistoryGraphLayout layout = new HistoryTestGraph().Add("m", "a", "b").Add("a").Add("b").Layout(options);

        Assert.Equal(["n0 |", "n0 |", "n0 |"], HistoryLayoutDescriber.DescribeAll(layout));
        Assert.True(layout.GetRow(0).IsMerge);
    }

    [Fact]
    public void Node_lanes_and_colours_follow_the_rows()
    {
        HistoryGraphLayout layout = new HistoryTestGraph().Add("x", "base").Add("y", "base").Add("base").Layout(Lanes);

        Assert.Equal([0, 1, 0], layout.NodeLanes.ToArray().Select(lane => (int)lane));
        Assert.Equal([0, 1, 0], layout.NodeColours.ToArray().Select(colour => (int)colour));
    }

    [Fact]
    public void Appending_in_pages_gives_the_same_rows_as_one_full_layout()
    {
        IReadOnlyList<HistoryCommitHeader> commits = BuildRandomDag();
        HistoryGraphLayout full = LayOutInPages(commits, commits.Count, HistoryGraphLayoutOptions.Default);
        HistoryGraphLayout paged = LayOutInPages(commits, 250, HistoryGraphLayoutOptions.Default);

        Assert.Equal(HistoryLayoutDescriber.DescribeAll(full), HistoryLayoutDescriber.DescribeAll(paged));
    }

    [Theory]
    [InlineData(HistoryGraphLayoutOptions.DefaultMaxLanes)]
    [InlineData(6)]
    public void Every_row_starts_with_the_lanes_the_row_before_ended_with(int maxLanes)
    {
        IReadOnlyList<HistoryCommitHeader> commits = BuildRandomDag();
        HistoryGraphLayout layout = LayOutInPages(commits, 500, new HistoryGraphLayoutOptions { MaxLanes = maxLanes });

        HashSet<int> previousBottom = [];

        for (int row = 0; row < layout.RowCount; row++)
        {
            HistoryGraphRow view = layout.GetRow(row);
            HashSet<int> top = TopLanes(view);

            Assert.True(previousBottom.SetEquals(top), $"Row {row}: top lanes differ from the lanes the previous row passed on.");
            Assert.True(view.NodeLane < maxLanes);
            previousBottom = BottomLanes(view);
        }

        Assert.True(layout.LaneCount <= maxLanes);
    }

    [Fact]
    public void No_two_segments_share_a_lane_at_the_top_edge_of_a_row()
    {
        IReadOnlyList<HistoryCommitHeader> commits = BuildRandomDag();
        HistoryGraphLayout layout = LayOutInPages(commits, commits.Count, HistoryGraphLayoutOptions.Default);

        for (int row = 0; row < layout.RowCount; row++)
        {
            HistoryGraphRow view = layout.GetRow(row);
            int[] tops = view.Segments.ToArray().Where(IsTopSegment).Select(segment => (int)segment.From).ToArray();

            Assert.Equal(tops.Length, tops.Distinct().Count());
        }
    }

    private static void AssertRowsChain(HistoryGraphLayout layout, int maxLanes)
    {
        HashSet<int> previousBottom = [];

        for (int row = 0; row < layout.RowCount; row++)
        {
            HistoryGraphRow view = layout.GetRow(row);
            Assert.True(previousBottom.SetEquals(TopLanes(view)), $"Row {row}: top lanes differ from the lanes the previous row passed on.");
            Assert.True(view.NodeLane < maxLanes);
            previousBottom = BottomLanes(view);
        }
    }

    private static bool IsTopSegment(HistoryGraphSegment segment)
    {
        return segment.Kind is HistoryGraphSegmentKind.Through or HistoryGraphSegmentKind.Incoming or HistoryGraphSegmentKind.CollapsedEnd;
    }

    private static HashSet<int> TopLanes(HistoryGraphRow row)
    {
        return row.Segments.ToArray().Where(IsTopSegment).Select(segment => (int)segment.From).ToHashSet();
    }

    private static HashSet<int> BottomLanes(HistoryGraphRow row)
    {
        var lanes = new HashSet<int>();

        foreach (HistoryGraphSegment segment in row.Segments)
        {
            if (segment.Kind == HistoryGraphSegmentKind.Through)
            {
                lanes.Add(segment.From);
            }
            else if (segment.Kind == HistoryGraphSegmentKind.Outgoing)
            {
                lanes.Add(segment.To);
            }
        }

        return lanes;
    }

    private static HistoryGraphLayout LayOutInPages(IReadOnlyList<HistoryCommitHeader> commits, int pageSize, HistoryGraphLayoutOptions options)
    {
        var store = new HistoryCommitStore();
        var layout = new HistoryGraphLayout(options);

        for (int start = 0; start < commits.Count; start += pageSize)
        {
            store.Append(commits.Skip(start).Take(pageSize).ToArray());
            layout.Extend(store);
        }

        return layout;
    }

    private static IReadOnlyList<HistoryCommitHeader> BuildRandomDag()
    {
        var random = new Random(RandomSeed);
        var graph = new HistoryTestGraph();

        for (int i = 0; i < RandomCommitCount; i++)
        {
            int available = Math.Min(ParentWindow, RandomCommitCount - 1 - i);
            int wanted = i == RandomCommitCount - 1 ? 0 : PickParentCount(random);
            string[] parents = Enumerable.Range(i + 1, available)
                .OrderBy(_ => random.Next())
                .Take(Math.Min(wanted, available))
                .Select(index => $"c{index}")
                .ToArray();

            graph.Add($"c{i}", parents);
        }

        return graph.Commits;
    }

    private static int PickParentCount(Random random)
    {
        int roll = random.Next(100);
        return roll switch
        {
            < 5 => 0,
            < 75 => 1,
            < 95 => 2,
            _ => 3,
        };
    }
}
