using System.Collections.Immutable;
using cGitDiff.Core.History;
using cGitDiff.Core.Stash;

namespace cGitDiff.Tests.History;

public sealed class HistoryGlobalModelTests
{
    private const int Bulk = 1000;

    [Fact]
    public void Default_branch_history_is_default_the_unmerged_work_of_the_current_branch_is_current_and_the_rest_is_other()
    {
        var graph = new HistoryTestGraph();
        graph.Add("feat2", "feat1").Add("main2", "main1").Add("feat1", "main1").Add("other1", "main0").Add("main1", "main0").Add("main0");
        HistoryGlobalRefSet refs = HistoryGlobalTestKit.RefsOf(
            HistoryTestGraph.IdOf("feat2"),
            HistoryTestGraph.IdOf("main2"),
            (HistoryTestGraph.IdOf("feat2"), "feat"),
            (HistoryTestGraph.IdOf("main2"), "main"),
            (HistoryTestGraph.IdOf("other1"), "other"));
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);

        HistoryGlobalTestKit.AppendInBatches(layout, graph.Commits, Bulk);

        Assert.Equal(HistoryGlobalNodeClass.Current, ClassOf(layout, "feat2"));
        Assert.Equal(HistoryGlobalNodeClass.Current, ClassOf(layout, "feat1"));
        Assert.Equal(HistoryGlobalNodeClass.Default, ClassOf(layout, "main2"));
        Assert.Equal(HistoryGlobalNodeClass.Default, ClassOf(layout, "main1"));
        Assert.Equal(HistoryGlobalNodeClass.Default, ClassOf(layout, "main0"));
        Assert.Equal(HistoryGlobalNodeClass.Other, ClassOf(layout, "other1"));
        HistoryGlobalLegendCounts counts = layout.GetLegendCounts();
        Assert.Equal((3, 2, 1, 0, 0), (counts.Default, counts.Current, counts.Other, counts.Stash, counts.Lost));
    }

    [Fact]
    public void A_commit_that_no_ref_reaches_is_lost()
    {
        var graph = new HistoryTestGraph();
        graph.Add("main1", "main0").Add("lost1", "main0").Add("main0");
        HistoryGlobalRefSet refs = HistoryGlobalTestKit.RefsOf(HistoryTestGraph.IdOf("main1"), HistoryTestGraph.IdOf("main1"), (HistoryTestGraph.IdOf("main1"), "main"));
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);

        HistoryGlobalTestKit.AppendInBatches(layout, graph.Commits, Bulk);

        Assert.Equal(HistoryGlobalNodeClass.Lost, ClassOf(layout, "lost1"));
        Assert.Equal(1, layout.GetLegendCounts().Lost);
    }

    [Fact]
    public void Retargeting_the_refs_recomputes_the_colours_without_moving_a_column()
    {
        var graph = new HistoryTestGraph();
        graph.Add("b2", "b1").Add("a2", "a1").Add("b1", "base").Add("a1", "base").Add("base");
        HistoryGlobalRefSet first = HistoryGlobalTestKit.RefsOf(HistoryTestGraph.IdOf("a2"), HistoryTestGraph.IdOf("b2"), (HistoryTestGraph.IdOf("a2"), "a"), (HistoryTestGraph.IdOf("b2"), "b"));
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(first);
        HistoryGlobalTestKit.AppendInBatches(layout, graph.Commits, Bulk);
        long version = layout.HighlightVersion;
        layout.TryGetPosition(0, out double xBefore, out _);
        Assert.Equal(HistoryGlobalNodeClass.Default, ClassOf(layout, "b2"));

        HistoryGlobalRefSet second = HistoryGlobalTestKit.RefsOf(HistoryTestGraph.IdOf("b2"), HistoryTestGraph.IdOf("a2"), (HistoryTestGraph.IdOf("a2"), "a"), (HistoryTestGraph.IdOf("b2"), "b"));
        HistoryGlobalRetarget result = layout.Retarget(second);

        Assert.Equal(HistoryGlobalRetarget.Applied, result);
        Assert.True(layout.HighlightVersion > version);
        Assert.Equal(HistoryGlobalNodeClass.Default, ClassOf(layout, "a2"));
        Assert.Equal(HistoryGlobalNodeClass.Current, ClassOf(layout, "b2"));
        layout.TryGetPosition(0, out double xAfter, out _);
        Assert.Equal(xBefore, xAfter);
    }

    [Fact]
    public void Retargeting_to_a_ref_set_with_a_commit_that_is_not_loaded_asks_for_a_reload()
    {
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);
        HistoryGlobalTestKit.AppendInBatches(layout, HistoryGlobalTestKit.Linear(10), Bulk);
        GitObjectId unknown = HistoryTestGraph.IdOf("not stored");
        HistoryGlobalRefSet other = HistoryGlobalTestKit.RefsOf(HistoryTestGraph.IdOf("c0"), HistoryTestGraph.IdOf("c0"), (unknown, "new-branch"));

        Assert.Equal(HistoryGlobalRetarget.NeedsReload, layout.Retarget(other));
    }

    [Fact]
    public void A_new_pill_that_widens_a_label_moves_older_columns_and_still_keeps_labels_apart()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(300, 9, 4);
        HistoryGlobalRefSet refs = HistoryGlobalTestKit.RefsOfSynthetic(headers, tips);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
        HistoryGlobalTestKit.AppendInBatches(layout, headers, Bulk);
        HistoryGlobalBounds before = layout.GetBounds();
        GitObjectId tip = tips[tips.Count / 2];
        var pills = new Dictionary<GitObjectId, ImmutableArray<HistoryGlobalPill>>(refs.PillsById)
        {
            [tip] = [new HistoryGlobalPill(HistoryGlobalPillKind.Tag, "a-rather-long-release-tag-name", "tag", "tag")],
        };

        var widened = new HistoryGlobalRefSet(refs.HeadId, refs.DefaultTipId, refs.TipIds, pills, []);

        HistoryGlobalRetarget result = layout.Retarget(widened);

        Assert.Equal(HistoryGlobalRetarget.Applied, result);
        Assert.True(layout.GetBounds().Width > before.Width);
        var list = new HistoryGlobalDrawList();
        layout.QueryDetailed(layout.GetBounds().Left, layout.GetBounds().Right, true, list);
        HistoryGlobalOverlapChecker.AssertNoOverlap(list);
    }

    [Fact]
    public void Search_finds_messages_authors_sha_prefixes_and_ref_names_and_orders_the_hits_newest_first()
    {
        var graph = new HistoryTestGraph();
        graph.Add("fix login", "base").Add("add feature", "base").Add("base");
        HistoryGlobalRefSet refs = HistoryGlobalTestKit.RefsOf(HistoryTestGraph.IdOf("fix login"), HistoryTestGraph.IdOf("fix login"), (HistoryTestGraph.IdOf("add feature"), "release/2.0"));
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
        HistoryGlobalTestKit.AppendInBatches(layout, graph.Commits, Bulk);

        HistoryGlobalSearchResult? byMessage = layout.Search("LOGIN", CancellationToken.None);
        HistoryGlobalSearchResult? byAuthor = layout.Search("test user", CancellationToken.None);
        HistoryGlobalSearchResult? byRef = layout.Search("release", CancellationToken.None);
        string shaStart = HistoryTestGraph.IdOf("base").ToString()[..8];
        HistoryGlobalSearchResult? bySha = layout.Search(shaStart, CancellationToken.None);
        HistoryGlobalSearchResult? none = layout.Search("nothing like this", CancellationToken.None);

        Assert.Equal([0], byMessage!.Rows);
        Assert.Equal([0, 1, 2], byAuthor!.Rows);
        Assert.Equal([1], byRef!.Rows);
        Assert.Equal([2], bySha!.Rows);
        Assert.Empty(none!.Rows);
        Assert.Null(layout.Search("   ", CancellationToken.None));
    }

    [Fact]
    public void Applying_a_search_marks_hits_in_the_draw_list_and_clearing_it_removes_them()
    {
        var graph = new HistoryTestGraph();
        graph.Add("fix login", "base").Add("add feature", "base").Add("base");
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);
        HistoryGlobalTestKit.AppendInBatches(layout, graph.Commits, Bulk);
        var list = new HistoryGlobalDrawList();

        layout.ApplySearch(layout.Search("login", CancellationToken.None));
        layout.QueryDetailed(-Bulk, Bulk, false, list);

        Assert.True(list.IsSearching);
        Assert.Equal(1, list.Nodes.ToArray().Count(node => node.Flags.HasFlag(HistoryGlobalNodeFlags.Hit)));

        layout.ApplySearch(null);
        layout.QueryDetailed(-Bulk, Bulk, false, list);

        Assert.False(list.IsSearching);
        Assert.DoesNotContain(list.Nodes.ToArray(), node => node.Flags.HasFlag(HistoryGlobalNodeFlags.Hit));
    }

    [Fact]
    public void The_bisect_range_flags_the_commits_that_the_session_calls_in_range()
    {
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);
        HistoryGlobalTestKit.AppendInBatches(layout, HistoryGlobalTestKit.Linear(20), Bulk);
        var inRange = new HashSet<GitObjectId> { HistoryTestGraph.IdOf("c3"), HistoryTestGraph.IdOf("c4") };
        var list = new HistoryGlobalDrawList();

        layout.ApplyBisect(inRange.Contains, null);
        layout.QueryDetailed(-Bulk, Bulk, false, list);

        Assert.True(list.IsBisecting);
        Assert.Equal(2, list.Nodes.ToArray().Count(node => node.Flags.HasFlag(HistoryGlobalNodeFlags.InBisect)));
        Assert.Equal(2, layout.GetLegendCounts().Bisect);
    }

    [Fact]
    public void The_pump_puts_a_stash_before_its_base_and_the_uncommitted_node_before_head_and_hides_the_stash_internals()
    {
        var graph = new HistoryTestGraph();
        graph.Add("main1", "main0").Add("main0");
        GitObjectId stashId = HistoryTestGraph.IdOf("stash0");
        GitObjectId indexId = HistoryTestGraph.IdOf("index0");
        var stashHeader = new HistoryCommitHeader(stashId, [HistoryTestGraph.IdOf("main0"), indexId], "A", "a@x", "A", "a@x", 10, 10, "WIP on main: abc message");
        HistoryGlobalStashPlan plan = HistoryGlobalStashPlan.FromHeaders([stashHeader]);
        HistoryGlobalRefSet refs = new(HistoryTestGraph.IdOf("main1"), HistoryTestGraph.IdOf("main1"), new HashSet<GitObjectId> { HistoryTestGraph.IdOf("main1") }, new Dictionary<GitObjectId, ImmutableArray<HistoryGlobalPill>>(), plan.Entries);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
        var pump = new HistoryGlobalPump(layout, plan);

        pump.Add(stashHeader);
        pump.Add(graph.Commits[0]);
        pump.Add(new HistoryCommitHeader(indexId, [HistoryTestGraph.IdOf("main0")], "A", "a@x", "A", "a@x", 9, 9, "index on main"));
        pump.Add(graph.Commits[1]);
        pump.Finish();

        string[] order = Enumerable.Range(0, layout.RowCount).Select(row => layout.Describe(row)!.Subject).ToArray();
        Assert.Equal(["Uncommitted changes", "main1", "WIP on main: abc message", "main0"], order);
        Assert.Equal(HistoryGlobalNodeClass.Stash, layout.Describe(2)!.Class);
        Assert.Equal("main", plan.Entries[0].Branch);
        Assert.True(layout.IsComplete);
    }

    [Fact]
    public void A_stash_whose_base_never_streams_in_is_still_added_at_the_end()
    {
        GitObjectId stashId = HistoryTestGraph.IdOf("stash0");
        var stashHeader = new HistoryCommitHeader(stashId, [HistoryTestGraph.IdOf("missing base")], "A", "a@x", "A", "a@x", 10, 10, "On main: later");
        HistoryGlobalStashPlan plan = HistoryGlobalStashPlan.FromHeaders([stashHeader]);
        HistoryGlobalRefSet refs = new(GitObjectId.Empty, GitObjectId.Empty, new HashSet<GitObjectId>(), new Dictionary<GitObjectId, ImmutableArray<HistoryGlobalPill>>(), plan.Entries);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
        var pump = new HistoryGlobalPump(layout, plan);

        pump.Finish();

        Assert.Equal(1, layout.RowCount);
        Assert.Equal(HistoryGlobalNodeClass.Stash, layout.Describe(0)!.Class);
    }

    [Fact]
    public void A_changing_count_of_uncommitted_files_rewrites_the_label_without_moving_a_column()
    {
        using HistoryGlobalLayout layout = LayoutWithUncommittedSlot();
        layout.SetUncommitted(new HistoryGlobalUncommitted(12, 5, 6, 1));
        layout.TryGetPosition(2, out double before, out _);
        var list = new HistoryGlobalDrawList();

        layout.SetUncommitted(new HistoryGlobalUncommitted(345, 5, 6, 1));
        layout.QueryDetailed(-Bulk, Bulk, true, list);

        layout.TryGetPosition(2, out double after, out _);
        Assert.Equal(before, after);
        Assert.Equal(0, layout.UncommittedRow);
        HistoryGlobalLabelDraw label = list.Labels.ToArray().Single(draw => draw.Row == 0);
        Assert.Equal("345 uncommitted", label.Pills.Single().Text);
        Assert.Equal(345, layout.Describe(0)!.Uncommitted.Count);
    }

    [Fact]
    public void A_clean_worktree_has_no_uncommitted_node_no_label_no_link_and_nothing_to_hit_or_find()
    {
        using HistoryGlobalLayout layout = LayoutWithUncommittedSlot();
        var list = new HistoryGlobalDrawList();
        layout.TryGetPosition(layout.UncommittedRow, out double wipX, out double wipY);

        layout.QueryDetailed(-Bulk, Bulk, true, list);
        HistoryGlobalHit hit = layout.HitTest(wipX, wipY, HistoryGlobalMetrics.HitRadiusSlack, true);
        int fromHeadToNewer = layout.FindNeighbor(layout.HeadRow, HistoryGlobalDirection.Newer);
        HistoryGlobalSearchResult? found = layout.Search("uncommitted", CancellationToken.None);

        Assert.DoesNotContain(list.Nodes.ToArray(), node => node.Class == HistoryGlobalNodeClass.Uncommitted);
        Assert.DoesNotContain(list.Edges.ToArray(), edge => edge.Class == HistoryGlobalNodeClass.Uncommitted);
        Assert.DoesNotContain(list.Labels.ToArray().SelectMany(label => label.Pills), pill => pill.Kind == HistoryGlobalPillKind.Uncommitted);
        Assert.Equal(2, list.Nodes.Length);
        Assert.Equal(HistoryGlobalHitKind.None, hit.Kind);
        Assert.Equal(-1, fromHeadToNewer);
        Assert.Empty(found!.Rows);
        Assert.Equal(0, layout.GetLegendCounts().Uncommitted);
    }

    [Fact]
    public void The_uncommitted_node_appears_with_changes_and_goes_again_when_the_worktree_is_clean_in_every_level_of_detail()
    {
        using HistoryGlobalLayout layout = LayoutWithUncommittedSlot();
        var detailed = new HistoryGlobalDrawList();
        var overview = new HistoryGlobalDrawList();

        layout.SetUncommitted(new HistoryGlobalUncommitted(3, 1, 2, 0));
        HistoryGlobalBounds dirtyBounds = layout.GetBounds();
        layout.QueryDetailed(-Bulk, Bulk, true, detailed);
        layout.QueryOverview(-Bulk, Bulk, HistoryGlobalMetrics.ColumnWidth, overview);
        bool nodeShown = detailed.Nodes.ToArray().Any(node => node.Class == HistoryGlobalNodeClass.Uncommitted);
        bool labelShown = detailed.Labels.ToArray().SelectMany(label => label.Pills).Any(pill => pill.Text == "3 uncommitted");
        bool linkShown = detailed.Edges.ToArray().Any(edge => edge.Class == HistoryGlobalNodeClass.Uncommitted);
        bool runShown = overview.Runs.ToArray().Any(run => run.Class == HistoryGlobalNodeClass.Uncommitted);
        HistoryGlobalOverlapChecker.AssertNoOverlap(detailed);

        layout.SetUncommitted(HistoryGlobalUncommitted.None);
        layout.QueryDetailed(-Bulk, Bulk, true, detailed);
        layout.QueryOverview(-Bulk, Bulk, HistoryGlobalMetrics.ColumnWidth, overview);

        Assert.True(nodeShown && labelShown && linkShown && runShown, "The node, its label, its link and its overview run show while the worktree has changes.");
        Assert.DoesNotContain(detailed.Nodes.ToArray(), node => node.Class == HistoryGlobalNodeClass.Uncommitted);
        Assert.DoesNotContain(overview.Runs.ToArray(), run => run.Class == HistoryGlobalNodeClass.Uncommitted);
        Assert.True(layout.GetBounds().Width < dirtyBounds.Width, "The room for the label is given back.");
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

    [Fact]
    public void Many_pills_on_one_commit_collapse_into_an_overflow_pill()
    {
        var graph = new HistoryTestGraph();
        graph.Add("tip");
        GitObjectId tip = HistoryTestGraph.IdOf("tip");
        ImmutableArray<HistoryGlobalPill> pills = [.. Enumerable.Range(0, 9).Select(i => new HistoryGlobalPill(HistoryGlobalPillKind.Tag, $"v{i}", $"v{i}", $"v{i}"))];
        var refs = new HistoryGlobalRefSet(tip, tip, new HashSet<GitObjectId> { tip }, new Dictionary<GitObjectId, ImmutableArray<HistoryGlobalPill>> { [tip] = pills }, []);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
        var list = new HistoryGlobalDrawList();

        HistoryGlobalTestKit.AppendInBatches(layout, graph.Commits, Bulk);
        layout.QueryDetailed(-Bulk, Bulk, true, list);

        ImmutableArray<HistoryGlobalPill> shown = list.Labels.ToArray().Single().Pills;
        Assert.Equal(HistoryGlobalMetrics.MaxPillsPerLabel, shown.Length);
        Assert.Equal(HistoryGlobalPillKind.Overflow, shown[^1].Kind);
        Assert.Equal("+6", shown[^1].Text);
        Assert.Equal(new[] { 0 }, HistoryGlobalSearchHitsOf(layout, "v8"));
    }

    [Fact]
    public void The_overview_merges_lane_runs_and_never_returns_more_than_the_drawable_budget()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(6000, 13, 3);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(headers, tips));
        HistoryGlobalTestKit.AppendInBatches(layout, headers, 500);
        HistoryGlobalBounds bounds = layout.GetBounds();
        var list = new HistoryGlobalDrawList();

        layout.QueryOverview(bounds.Left, bounds.Right, bounds.Width / 4000, list);

        Assert.True(list.Runs.Length > 0);
        Assert.True(list.DrawableCount <= HistoryGlobalMetrics.MaxDrawables);
        Assert.All(list.Runs.ToArray(), run => Assert.True(run.X1 > run.X0));
    }

    [Fact]
    public void The_overview_coarsens_its_cells_when_the_runs_would_exceed_the_budget()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(4000, 17, 2);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(headers, tips));
        HistoryGlobalTestKit.AppendInBatches(layout, headers, 500);
        HistoryGlobalBounds bounds = layout.GetBounds();
        var list = new HistoryGlobalDrawList();

        layout.QueryOverview(bounds.Left, bounds.Right, HistoryGlobalMetrics.ColumnWidth / 4, list);

        Assert.True(list.Runs.Length <= HistoryGlobalMetrics.MaxDrawables);
    }

    private static int[] HistoryGlobalSearchHitsOf(HistoryGlobalLayout layout, string text)
    {
        return layout.Search(text, CancellationToken.None)!.Rows;
    }

    private static HistoryGlobalNodeClass ClassOf(HistoryGlobalLayout layout, string name)
    {
        Assert.True(layout.TryGetRow(HistoryTestGraph.IdOf(name), out int row));
        return layout.Describe(row)!.Class;
    }
}
