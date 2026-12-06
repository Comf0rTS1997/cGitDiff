using System.Collections.Immutable;
using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryGlobalReplayPlanTests
{
    [Fact]
    public void A_linear_history_replays_from_the_root_to_the_tip()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(
            [Commit("c0", 400, "c1"), Commit("c1", 300, "c2"), Commit("c2", 200, "c3"), Commit("c3", 100)]);

        Assert.Equal(["c3", "c2", "c1", "c0"], fixture.Order());
        Assert.Equal(4, fixture.Plan.Count);
        Assert.Equal(100, fixture.Plan.StartSeconds);
        Assert.Equal(400, fixture.Plan.EndSeconds);
    }

    [Fact]
    public void A_merge_comes_after_both_of_its_parents_and_the_branches_interleave_by_time()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(
            [Commit("m", 300, "a", "b"), Commit("a", 200, "r"), Commit("b", 150, "r"), Commit("r", 100)]);

        Assert.Equal(["r", "b", "a", "m"], fixture.Order());
    }

    [Fact]
    public void A_child_stamped_before_its_parent_waits_for_the_parent_and_so_does_everything_built_on_it()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(
            [Commit("g", 700, "c"), Commit("c", 100, "p"), Commit("p", 500, "r"), Commit("r", 50)]);

        Assert.Equal(["r", "p", "c", "g"], fixture.Order());
        Assert.Equal(500, fixture.Plan.SecondsAt(fixture.Plan.RankOf(fixture.RowOf("c"))));
        Assert.Equal(700, fixture.Plan.EndSeconds);
    }

    [Fact]
    public void A_skewed_commit_is_ordered_by_the_latest_time_among_its_ancestors()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(
            [Commit("tip", 900, "late", "side"), Commit("late", 100, "mid"), Commit("side", 400, "root"), Commit("mid", 800, "root"), Commit("root", 10)]);

        Assert.Equal(["root", "side", "mid", "late", "tip"], fixture.Order());
    }

    [Fact]
    public void Equal_times_put_the_older_row_first_so_a_parent_still_precedes_its_children()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(
            [Commit("c0", 500, "c1"), Commit("c1", 500, "c2"), Commit("c2", 500)]);

        Assert.Equal(["c2", "c1", "c0"], fixture.Order());
        Assert.Equal(500, fixture.Plan.StartSeconds);
        Assert.Equal(500, fixture.Plan.EndSeconds);
    }

    [Fact]
    public void Siblings_with_equal_times_are_ordered_older_row_first()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(
            [Commit("x", 200, "r"), Commit("y", 200, "r"), Commit("r", 100)]);

        Assert.Equal(["r", "y", "x"], fixture.Order());
    }

    [Fact]
    public void A_single_commit_is_a_plan_of_one()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of([Commit("only", 123)]);

        Assert.Equal(1, fixture.Plan.Count);
        Assert.Equal(0, fixture.Plan.RowAt(0));
        Assert.Equal(0, fixture.Plan.RankOf(0));
        Assert.Equal(123, fixture.Plan.StartSeconds);
        Assert.Equal(123, fixture.Plan.EndSeconds);
        Assert.Equal(0, fixture.Plan.CountAt(122));
        Assert.Equal(1, fixture.Plan.CountAt(123));
    }

    [Fact]
    public void An_empty_complete_map_is_an_empty_plan()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of([]);

        Assert.Equal(0, fixture.Plan.Count);
        Assert.Equal(0, fixture.Plan.StartSeconds);
        Assert.Equal(0, fixture.Plan.EndSeconds);
        Assert.Equal(0, fixture.Plan.CountAt(long.MaxValue));
    }

    [Fact]
    public void A_parent_that_is_not_loaded_is_skipped()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(
            [Commit("c1", 200, "c0", "gone"), Commit("c0", 100, "gone")]);

        Assert.Equal(["c0", "c1"], fixture.Order());
    }

    [Fact]
    public void Stash_and_uncommitted_rows_are_part_of_the_plan_when_the_working_tree_has_changes()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.OfPumped(
            [Commit("c0", 400, "c1"), Commit("c1", 300, "c2"), Commit("c2", 200, "c3"), Commit("c3", 100)],
            [StashOn("stash", 900, "c2", "stash-index")],
            HistoryGlobalReplayPlanFixture.Dirty);

        Assert.Equal(6, fixture.Plan.Count);
        Assert.Equal(["c3", "c2", "c1", "c0", HistoryGlobalReplayPlanFixture.UncommittedName, "stash"], fixture.Order());
        Assert.Equal(900, fixture.Plan.EndSeconds);
    }

    [Fact]
    public void A_dirty_working_tree_puts_the_uncommitted_row_last_when_no_stash_is_newer_than_head()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.OfPumped(
            [Commit("c0", 400, "c1"), Commit("c1", 300)],
            [StashOn("stash", 5, "c1", "stash-index")],
            HistoryGlobalReplayPlanFixture.Dirty);

        Assert.Equal(["c1", "stash", "c0", HistoryGlobalReplayPlanFixture.UncommittedName], fixture.Order());
        Assert.Equal(fixture.Plan.Count - 1, fixture.Plan.RankOf(fixture.RowOf(HistoryGlobalReplayPlanFixture.UncommittedName)));
        Assert.Equal(300, fixture.Plan.SecondsAt(fixture.Plan.RankOf(fixture.RowOf("stash"))));
    }

    [Fact]
    public void A_clean_working_tree_leaves_the_hidden_uncommitted_row_out_of_the_plan()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.OfPumped(
            [Commit("c0", 400, "c1"), Commit("c1", 300, "c2"), Commit("c2", 200, "c3"), Commit("c3", 100)],
            [StashOn("stash", 900, "c2", "stash-index")],
            HistoryGlobalUncommitted.None);
        int uncommittedRow = fixture.RowOf(HistoryGlobalReplayPlanFixture.UncommittedName);

        Assert.Equal(6, fixture.Layout.RowCount);
        Assert.Equal(5, fixture.Plan.Count);
        Assert.Equal(["c3", "c2", "c1", "c0", "stash"], fixture.Order());
        Assert.Equal(HistoryGlobalReplayPlan.NotInPlan, fixture.Plan.RankOf(uncommittedRow));
        Assert.Equal(900, fixture.Plan.EndSeconds);
        Assert.False(new HistoryGlobalReveal(fixture.Plan, fixture.Plan.Count).IsRevealed(uncommittedRow));
        HistoryGlobalReplayPlanFixture.AssertWellFormed(fixture.Layout, fixture.Plan);
    }

    [Fact]
    public void A_clean_working_tree_leaves_a_plan_that_ends_at_head()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.OfPumped(
            [Commit("c0", 400, "c1"), Commit("c1", 300)],
            [],
            HistoryGlobalUncommitted.None);

        Assert.Equal(["c1", "c0"], fixture.Order());
        Assert.Equal(400, fixture.Plan.EndSeconds);
        Assert.Equal(2, fixture.Plan.CountAt(long.MaxValue));
    }

    [Fact]
    public void A_row_outside_the_map_is_not_in_the_plan_and_is_never_revealed()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of([Commit("c0", 400, "c1"), Commit("c1", 300)]);
        var everything = new HistoryGlobalReveal(fixture.Plan, fixture.Plan.Count);

        Assert.Equal(HistoryGlobalReplayPlan.NotInPlan, fixture.Plan.RankOf(-1));
        Assert.Equal(HistoryGlobalReplayPlan.NotInPlan, fixture.Plan.RankOf(fixture.Plan.Count));
        Assert.Equal(HistoryGlobalReplayPlan.NotInPlan, fixture.Plan.RankOf(int.MaxValue));
        Assert.False(everything.IsRevealed(-1));
        Assert.False(everything.IsRevealed(fixture.Plan.Count));
        Assert.False(everything.IsRevealed(int.MaxValue));
    }

    [Fact]
    public void A_stash_older_than_its_base_waits_for_the_base()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.OfPumped(
            [Commit("c0", 400, "c1"), Commit("c1", 300)],
            [StashOn("stash", 5, "c1", "stash-index")],
            HistoryGlobalUncommitted.None);

        Assert.Equal(["c1", "stash", "c0"], fixture.Order());
        Assert.Equal(300, fixture.Plan.SecondsAt(fixture.Plan.RankOf(fixture.RowOf("stash"))));
    }

    [Fact]
    public void A_commit_only_a_reflog_reaches_replays_beside_the_history_it_hangs_on()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(
            [Commit("c0", 400, "c1"), Commit("lost", 250, "c2"), Commit("c1", 300, "c2"), Commit("c2", 200)]);

        Assert.Equal(["c2", "lost", "c1", "c0"], fixture.Order());
    }

    [Fact]
    public void Rank_and_row_are_inverse_and_the_times_never_decrease()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, _) = HistoryGlobalTestKit.Synthetic(500, 3, 5);
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(headers);

        Assert.Equal(headers.Count, fixture.Plan.Count);
        HistoryGlobalReplayPlanFixture.AssertWellFormed(fixture.Layout, fixture.Plan);
    }

    [Fact]
    public void Random_clock_skew_keeps_every_parent_before_its_children_and_matches_a_brute_force_oracle()
    {
        const int seeds = 25;

        for (int seed = 0; seed < seeds; seed++)
        {
            IReadOnlyList<HistoryCommitHeader> headers = HistoryGlobalReplayPlanFixture.WithRandomTimes(seed);
            using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(headers);

            HistoryGlobalReplayPlanFixture.AssertWellFormed(fixture.Layout, fixture.Plan);
            HistoryGlobalReplayPlanFixture.AssertMatchesOracle(headers, fixture.Layout, fixture.Plan);
        }
    }

    [Fact]
    public async Task The_plan_builds_on_a_pool_thread_beside_readers_without_changing_the_layout()
    {
        const int commits = 5_000;
        const int readers = 4;
        (IReadOnlyList<HistoryCommitHeader> headers, _) = HistoryGlobalTestKit.Synthetic(commits, 5, 6);
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(headers);
        long version = fixture.Layout.Version;
        using var stop = new CancellationTokenSource();
        Task[] readerTasks = [.. Enumerable.Range(0, readers).Select(_ => Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                fixture.Layout.GetBounds();
            }
        }))];

        HistoryGlobalReplayPlan built = await Task.Run(() => HistoryGlobalReplayPlan.Build(fixture.Layout, CancellationToken.None));
        await stop.CancelAsync();
        await Task.WhenAll(readerTasks);

        Assert.Equal(fixture.Plan.Count, built.Count);
        Assert.Equal(fixture.Order(), Enumerable.Range(0, built.Count).Select(rank => fixture.NameOfRow(built.RowAt(rank))));
        Assert.Equal(version, fixture.Layout.Version);
    }

    [Fact]
    public void A_layout_that_is_still_loading_cannot_be_planned()
    {
        HistoryGlobalRefSet refs = HistoryGlobalTestKit.RefsOf(HistoryTestGraph.IdOf("c0"), HistoryTestGraph.IdOf("c0"));
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
        layout.Append([Commit("c0", 100)]);

        Assert.Throws<InvalidOperationException>(() => HistoryGlobalReplayPlan.Build(layout, CancellationToken.None));
    }

    [Fact]
    public void A_log_order_that_lists_a_parent_before_its_child_is_rejected()
    {
        using HistoryGlobalLayout layout = HistoryGlobalReplayPlanFixture.LayoutOf([Commit("parent", 100), Commit("child", 200, "parent")]);

        Assert.Throws<InvalidOperationException>(() => HistoryGlobalReplayPlan.Build(layout, CancellationToken.None));
    }

    [Fact]
    public void A_cancelled_token_stops_the_build()
    {
        using HistoryGlobalLayout layout = HistoryGlobalReplayPlanFixture.LayoutOf([Commit("c0", 200, "c1"), Commit("c1", 100)]);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.Throws<OperationCanceledException>(() => HistoryGlobalReplayPlan.Build(layout, cancel.Token));
    }

    [Fact]
    public void A_cancelled_token_stops_the_build_of_a_long_history_too()
    {
        IReadOnlyList<HistoryCommitHeader> headers = HistoryGlobalTestKit.Linear(10_000);
        using HistoryGlobalLayout layout = HistoryGlobalReplayPlanFixture.LayoutOf(headers);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.Throws<OperationCanceledException>(() => HistoryGlobalReplayPlan.Build(layout, cancel.Token));
    }

    [Fact]
    public void Count_at_counts_the_commits_whose_time_is_at_most_the_given_second()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(
            [Commit("c3", 300, "c2"), Commit("c2", 200, "c1"), Commit("c1", 200, "c0"), Commit("c0", 100)]);
        HistoryGlobalReplayPlan plan = fixture.Plan;

        Assert.Equal(0, plan.CountAt(long.MinValue));
        Assert.Equal(0, plan.CountAt(99));
        Assert.Equal(1, plan.CountAt(100));
        Assert.Equal(1, plan.CountAt(199));
        Assert.Equal(3, plan.CountAt(200));
        Assert.Equal(3, plan.CountAt(299));
        Assert.Equal(4, plan.CountAt(300));
        Assert.Equal(4, plan.CountAt(long.MaxValue));
    }

    [Fact]
    public void Count_at_agrees_with_a_linear_scan_for_every_second_of_a_skewed_history()
    {
        IReadOnlyList<HistoryCommitHeader> headers = HistoryGlobalReplayPlanFixture.WithRandomTimes(7);
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(headers);
        HistoryGlobalReplayPlan plan = fixture.Plan;

        for (long second = plan.StartSeconds - 1; second <= plan.EndSeconds + 1; second++)
        {
            int expected = 0;

            while (expected < plan.Count && plan.SecondsAt(expected) <= second)
            {
                expected++;
            }

            Assert.Equal(expected, plan.CountAt(second));
        }
    }

    [Fact]
    public void Times_far_apart_still_order_correctly()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(
            [Commit("c2", long.MaxValue / 2, "c1"), Commit("c1", 0, "c0"), Commit("c0", long.MinValue / 2)]);

        Assert.Equal(["c0", "c1", "c2"], fixture.Order());
    }

    [Fact]
    public void A_reveal_shows_exactly_the_first_count_ranks()
    {
        using HistoryGlobalReplayPlanFixture fixture = HistoryGlobalReplayPlanFixture.Of(
            [Commit("c0", 400, "c1"), Commit("c1", 300, "c2"), Commit("c2", 200)]);
        var reveal = new HistoryGlobalReveal(fixture.Plan, 2);

        Assert.False(reveal.IsRevealed(fixture.RowOf("c0")));
        Assert.True(reveal.IsRevealed(fixture.RowOf("c1")));
        Assert.True(reveal.IsRevealed(fixture.RowOf("c2")));
        Assert.False(new HistoryGlobalReveal(fixture.Plan, 0).IsRevealed(fixture.RowOf("c2")));
        Assert.True(new HistoryGlobalReveal(fixture.Plan, fixture.Plan.Count).IsRevealed(fixture.RowOf("c0")));
    }

    private static HistoryCommitHeader Commit(string name, long seconds, params string[] parents)
    {
        return HistoryGlobalReplayPlanFixture.Commit(name, seconds, parents);
    }

    private static HistoryCommitHeader StashOn(string name, long seconds, string baseName, string indexName)
    {
        return HistoryGlobalReplayPlanFixture.Commit(name, seconds, baseName, indexName);
    }
}

/// <summary>Builds a layout and its replay plan from hand-made commits with chosen times, and checks a plan against an independent oracle.</summary>
internal sealed class HistoryGlobalReplayPlanFixture : IDisposable
{
    public const string UncommittedName = "uncommitted";

    private const string Person = "Replay Tester";
    private const string Email = "replay@example.com";
    private const int BatchSize = 500;
    private const int RandomCommits = 160;
    private const int RandomBranchEvery = 4;
    private const long RandomTimeSpread = 40;

    private readonly Dictionary<GitObjectId, string> names;

    private HistoryGlobalReplayPlanFixture(HistoryGlobalLayout layout, Dictionary<GitObjectId, string> names)
    {
        Layout = layout;
        this.names = names;
        Plan = HistoryGlobalReplayPlan.Build(layout, CancellationToken.None);
    }

    /// <summary>A working tree with changes, which makes the uncommitted node visible.</summary>
    public static HistoryGlobalUncommitted Dirty { get; } = new(3, 1, 2, 0);

    public HistoryGlobalLayout Layout { get; }

    public HistoryGlobalReplayPlan Plan { get; }

    public static HistoryCommitHeader Commit(string name, long seconds, params string[] parents)
    {
        ImmutableArray<GitObjectId> parentIds = [.. parents.Select(HistoryTestGraph.IdOf)];
        return new HistoryCommitHeader(HistoryTestGraph.IdOf(name), parentIds, Person, Email, Person, Email, seconds, seconds, name);
    }

    public static HistoryGlobalLayout LayoutOf(IReadOnlyList<HistoryCommitHeader> newestFirst)
    {
        HistoryGlobalRefSet refs = newestFirst.Count == 0 ? HistoryGlobalRefSet.Empty : HistoryGlobalTestKit.RefsOf(newestFirst[0].Id, newestFirst[0].Id);
        HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
        HistoryGlobalTestKit.AppendInBatches(layout, newestFirst, BatchSize);
        return layout;
    }

    public static HistoryGlobalReplayPlanFixture Of(IReadOnlyList<HistoryCommitHeader> newestFirst)
    {
        return new HistoryGlobalReplayPlanFixture(LayoutOf(newestFirst), NamesOf(newestFirst));
    }

    /// <summary>Streams the commits through the pump like the loader does, so the stash rows and the uncommitted row are slipped in beside their base.</summary>
    public static HistoryGlobalLayout PumpedLayout(IReadOnlyList<HistoryCommitHeader> newestFirst, IReadOnlyList<HistoryCommitHeader> stashReflog)
    {
        HistoryGlobalRefSet refs = HistoryGlobalTestKit.RefsOf(newestFirst[0].Id, newestFirst[0].Id);
        HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
        var pump = new HistoryGlobalPump(layout, HistoryGlobalStashPlan.FromHeaders(stashReflog));

        foreach (HistoryCommitHeader header in newestFirst)
        {
            pump.Add(header);
        }

        pump.Finish();
        return layout;
    }

    /// <summary>A pumped layout whose working tree is in the given state; a clean state hides the uncommitted row.</summary>
    public static HistoryGlobalReplayPlanFixture OfPumped(IReadOnlyList<HistoryCommitHeader> newestFirst, IReadOnlyList<HistoryCommitHeader> stashReflog, HistoryGlobalUncommitted uncommitted)
    {
        HistoryGlobalLayout layout = PumpedLayout(newestFirst, stashReflog);
        layout.SetUncommitted(uncommitted);
        Dictionary<GitObjectId, string> names = NamesOf(newestFirst.Concat(stashReflog).ToList());
        names[HistoryGlobalIds.Uncommitted] = UncommittedName;
        return new HistoryGlobalReplayPlanFixture(layout, names);
    }

    /// <summary>A branchy history whose committer times are shuffled inside a narrow window, so many commits are older than their parents.</summary>
    public static IReadOnlyList<HistoryCommitHeader> WithRandomTimes(int seed)
    {
        (IReadOnlyList<HistoryCommitHeader> headers, _) = HistoryGlobalTestKit.Synthetic(RandomCommits, seed, RandomBranchEvery);
        var random = new Random(seed);
        return [.. headers.Select(header => header with { CommitterTimeUnix = header.CommitterTimeUnix + random.NextInt64(RandomTimeSpread) })];
    }

    /// <summary>The checks every plan must pass: row and rank are inverse, the times never decrease and a parent comes before its children.</summary>
    public static void AssertWellFormed(HistoryGlobalLayout layout, HistoryGlobalReplayPlan plan)
    {
        int notInPlan = 0;

        for (int row = 0; row < layout.RowCount; row++)
        {
            int rank = plan.RankOf(row);

            if (rank == HistoryGlobalReplayPlan.NotInPlan)
            {
                Assert.Equal(HistoryGlobalIds.Uncommitted, layout.IdOf(row));
                notInPlan++;
            }
            else
            {
                Assert.Equal(row, plan.RowAt(rank));
            }
        }

        Assert.Equal(layout.RowCount - notInPlan, plan.Count);

        for (int rank = 0; rank < plan.Count; rank++)
        {
            Assert.Equal(rank, plan.RankOf(plan.RowAt(rank)));

            if (rank > 0)
            {
                Assert.True(plan.SecondsAt(rank - 1) <= plan.SecondsAt(rank), $"The time falls at rank {rank}.");
            }
        }
    }

    /// <summary>Recomputes every effective time by plain recursion and checks that the plan holds them in that order, parents first, older row first on a tie.</summary>
    public static void AssertMatchesOracle(IReadOnlyList<HistoryCommitHeader> headers, HistoryGlobalLayout layout, HistoryGlobalReplayPlan plan)
    {
        var byId = headers.ToDictionary(header => header.Id);
        var memo = new Dictionary<GitObjectId, long>();

        for (int rank = 0; rank < plan.Count; rank++)
        {
            int row = plan.RowAt(rank);
            GitObjectId id = layout.IdOf(row);
            Assert.Equal(EffectiveOf(id, byId, memo), plan.SecondsAt(rank));

            foreach (GitObjectId parent in byId[id].Parents)
            {
                Assert.True(layout.TryGetRow(parent, out int parentRow));
                Assert.True(plan.RankOf(parentRow) < rank, $"Row {row} comes before its parent row {parentRow}.");
            }

            if (rank > 0 && plan.SecondsAt(rank - 1) == plan.SecondsAt(rank))
            {
                Assert.True(plan.RowAt(rank - 1) > row, $"Rank {rank} breaks the tie the wrong way round.");
            }
        }
    }

    public int RowOf(string name)
    {
        GitObjectId id = name == UncommittedName ? HistoryGlobalIds.Uncommitted : HistoryTestGraph.IdOf(name);
        Assert.True(Layout.TryGetRow(id, out int row), $"{name} is not in the layout.");
        return row;
    }

    public string[] Order()
    {
        return [.. Enumerable.Range(0, Plan.Count).Select(rank => NameOfRow(Plan.RowAt(rank)))];
    }

    public string NameOfRow(int row)
    {
        return names[Layout.IdOf(row)];
    }

    public void Dispose()
    {
        Layout.Dispose();
    }

    private static Dictionary<GitObjectId, string> NamesOf(IReadOnlyList<HistoryCommitHeader> headers)
    {
        var map = new Dictionary<GitObjectId, string>();

        foreach (HistoryCommitHeader header in headers)
        {
            map[header.Id] = header.Subject;
        }

        return map;
    }

    private static long EffectiveOf(GitObjectId id, Dictionary<GitObjectId, HistoryCommitHeader> byId, Dictionary<GitObjectId, long> memo)
    {
        if (memo.TryGetValue(id, out long known))
        {
            return known;
        }

        HistoryCommitHeader header = byId[id];
        long seconds = header.CommitterTimeUnix;

        foreach (GitObjectId parent in header.Parents.Where(byId.ContainsKey))
        {
            seconds = Math.Max(seconds, EffectiveOf(parent, byId, memo));
        }

        memo[id] = seconds;
        return seconds;
    }
}
