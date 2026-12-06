using System.Collections.Immutable;
using System.Text;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;

namespace cGitDiff.Tests.History;

/// <summary>Regression tests for the findings of the code review that concern the Global map core.</summary>
public sealed class HistoryGlobalReviewFixTests
{
    private const int Tips = 100;
    private const int BatchSize = 500;
    private const double Wide = 100_000_000;

    [Fact]
    public void With_more_lanes_than_the_layout_allows_no_edge_runs_through_a_node_that_is_not_its_own()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, _) = ManyTipsGraph(Tips);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);

        HistoryGlobalTestKit.AppendInBatches(layout, headers, BatchSize);

        Assert.True(layout.CutLaneCount > 0, "The graph has to cut lanes for this test to mean anything.");
        var list = new HistoryGlobalDrawList();
        layout.QueryDetailed(-Wide, Wide, false, list);
        AssertNoForeignNodes(list);
    }

    [Fact]
    public void An_edge_whose_lane_was_cut_while_its_parent_was_missing_is_drawn_as_a_stub_and_stays_one_after_the_parent_arrives()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, _) = ManyTipsGraph(Tips);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);

        layout.Append(headers.Take(Tips + 10).ToArray());
        var partial = new HistoryGlobalDrawList();
        layout.QueryDetailed(-Wide, Wide, false, partial);
        AssertNoForeignNodes(partial);
        layout.Append(headers.Skip(Tips + 10).ToArray());
        layout.MarkComplete();
        var whole = new HistoryGlobalDrawList();
        layout.QueryDetailed(-Wide, Wide, false, whole);

        AssertNoForeignNodes(whole);
        Assert.Contains(whole.Edges.ToArray(), edge => edge.IsCut);
    }

    [Fact]
    public void Writes_to_a_disposed_layout_are_ignored_instead_of_throwing_from_the_background()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, _) = HistoryGlobalTestKit.Synthetic(300, 3, 5);
        HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);
        layout.Append(headers.Take(100).ToArray());

        layout.Dispose();

        layout.Append(headers.Skip(100).ToArray());
        layout.MarkComplete();
        layout.SetUncommitted(new HistoryGlobalUncommitted(3, 1, 2, 0));
        layout.ApplyBisect(_ => true, _ => BisectMark.Good);
        layout.ApplySearch(null);
        Assert.Equal(HistoryGlobalRetarget.Applied, layout.Retarget(HistoryGlobalRefSet.Empty));
        layout.RecomputeHighlightsOnly(HistoryGlobalRefSet.Empty);
        Assert.True(layout.IsClosed);
        Assert.Equal(100, layout.RowCount);
        Assert.False(layout.IsComplete);
    }

    [Fact]
    public void The_pump_keeps_feeding_a_layout_that_was_disposed_meanwhile_without_an_exception()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, _) = HistoryGlobalTestKit.Synthetic(1500, 3, 5);
        HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);
        var pump = new HistoryGlobalPump(layout, HistoryGlobalStashPlan.Empty);

        foreach (HistoryCommitHeader header in headers.Take(700))
        {
            pump.Add(header);
        }

        layout.Dispose();

        foreach (HistoryCommitHeader header in headers.Skip(700))
        {
            pump.Add(header);
        }

        pump.Finish();
        Assert.True(layout.RowCount <= BatchSize);
    }

    [Fact]
    public async Task The_loader_stops_at_the_next_record_once_cancelled_even_if_the_source_keeps_buffered_records_coming()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, _) = HistoryGlobalTestKit.Synthetic(2000, 3, 5);
        using var cancel = new CancellationTokenSource();
        var client = new BufferedRecordsClient(headers, cancel, 3);
        var loader = new HistoryGlobalLoader(new SingleClientFactory(client));
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalRefSet.Empty);
        RepoContext repo = new(Path.GetTempPath(), Path.GetTempPath(), Path.GetTempPath(), true, "fake");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loader.LoadAsync(repo, layout, HistoryGlobalStashPlan.Empty, cancel.Token));

        Assert.True(client.Yielded < 20, $"The loader read {client.Yielded} records after being cancelled.");
        Assert.False(layout.IsComplete);
    }

    [Fact]
    public void A_stash_commit_listed_twice_is_one_stash_node_and_one_entry()
    {
        GitObjectId stashId = HistoryTestGraph.IdOf("stash");
        GitObjectId baseId = HistoryTestGraph.IdOf("base");
        HistoryCommitHeader Stash(string message) => new(stashId, [baseId, HistoryTestGraph.IdOf("index")], "A", "a@x", "A", "a@x", 10, 10, message);

        HistoryGlobalStashPlan plan = HistoryGlobalStashPlan.FromHeaders([Stash("On main: again"), Stash("On main: first")]);
        var refs = new HistoryGlobalRefSet(GitObjectId.Empty, GitObjectId.Empty, new HashSet<GitObjectId>(), new Dictionary<GitObjectId, ImmutableArray<HistoryGlobalPill>>(), [new StashEntry(0, stashId, "a", "main", DateTimeOffset.UnixEpoch), new StashEntry(1, stashId, "b", "main", DateTimeOffset.UnixEpoch)]);

        Assert.Single(plan.Entries);
        Assert.Single(plan.Headers);
        Assert.Single(refs.StashById);
        Assert.Equal(0, plan.Entries[0].Index);
    }

    [Fact]
    public void Marked_commits_get_a_bisect_pill_first_in_their_label_and_a_commit_without_refs_gets_a_label_of_its_own()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(400, 5, 6);
        HistoryGlobalRefSet refs = HistoryGlobalTestKit.RefsOfSynthetic(headers, tips);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(refs);
        HistoryGlobalTestKit.AppendInBatches(layout, headers, BatchSize);
        GitObjectId tip = tips[1];
        GitObjectId plain = headers[200].Id;
        var marks = new Dictionary<GitObjectId, BisectMark> { [tip] = BisectMark.Bad, [plain] = BisectMark.Good, [headers[210].Id] = BisectMark.Skipped, [headers[220].Id] = BisectMark.Testing, [headers[230].Id] = BisectMark.FirstBad };
        var list = new HistoryGlobalDrawList();
        HistoryGlobalBounds before = layout.GetBounds();

        layout.ApplyBisect(id => marks.ContainsKey(id), id => marks.GetValueOrDefault(id, BisectMark.None));
        layout.QueryDetailed(layout.GetBounds().Left - 100, layout.GetBounds().Right + 100, true, list);

        Dictionary<int, HistoryGlobalLabelDraw> byRow = list.Labels.ToArray().ToDictionary(label => label.Row);
        layout.TryGetRow(tip, out int tipRow);
        layout.TryGetRow(plain, out int plainRow);
        Assert.Equal(HistoryGlobalPillKind.BisectBad, byRow[tipRow].Pills[0].Kind);
        Assert.Equal("bad", byRow[tipRow].Pills[0].Text);
        Assert.Equal("Bisect: bad", byRow[tipRow].Pills[0].Tooltip);
        Assert.True(byRow[tipRow].Pills.Length > 1, "The ref pills stay behind the bisect pill.");
        Assert.Equal(HistoryGlobalPillKind.BisectGood, Assert.Single(byRow[plainRow].Pills).Kind);
        Assert.Contains(list.Labels.ToArray(), label => label.Pills.Any(pill => pill.Kind == HistoryGlobalPillKind.BisectSkipped && pill.Text == "skipped"));
        Assert.Contains(list.Labels.ToArray(), label => label.Pills.Any(pill => pill.Kind == HistoryGlobalPillKind.BisectTesting));
        Assert.Contains(list.Labels.ToArray(), label => label.Pills.Any(pill => pill.Kind == HistoryGlobalPillKind.BisectFirstBad && pill.Text == "first bad"));
        Assert.All(list.Labels.ToArray().SelectMany(label => label.Pills).Where(pill => pill.IsBisect), pill => Assert.False(pill.HasMenu));
        Assert.True(layout.GetBounds().Width >= before.Width);
    }

    [Fact]
    public void Labels_with_bisect_pills_on_many_commits_never_overlap_another_label_a_node_or_an_edge()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(900, 21, 3);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(headers, tips));
        HistoryGlobalTestKit.AppendInBatches(layout, headers, BatchSize);
        BisectMark[] kinds = [BisectMark.Good, BisectMark.Bad, BisectMark.Skipped, BisectMark.Testing, BisectMark.FirstBad];
        var marks = headers.Where((_, index) => index % 3 == 0).Select((header, index) => (header.Id, Mark: kinds[index % kinds.Length])).ToDictionary(pair => pair.Id, pair => pair.Mark);
        var list = new HistoryGlobalDrawList();

        layout.ApplyBisect(id => marks.ContainsKey(id), id => marks.GetValueOrDefault(id, BisectMark.None));
        HistoryGlobalBounds bounds = layout.GetBounds();
        layout.QueryDetailed(bounds.Left - HistoryGlobalMetrics.Padding, bounds.Right + HistoryGlobalMetrics.Padding, true, list);

        Assert.True(list.Labels.Length > 250, "A third of the commits carry a bisect pill.");
        HistoryGlobalOverlapChecker.AssertNoOverlap(list);
    }

    [Fact]
    public void Ending_the_bisect_takes_the_pills_away_and_the_map_returns_to_its_old_size_and_search_ignores_them()
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(300, 8, 5);
        using HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(headers, tips));
        HistoryGlobalTestKit.AppendInBatches(layout, headers, BatchSize);
        HistoryGlobalBounds before = layout.GetBounds();
        var list = new HistoryGlobalDrawList();
        layout.QueryDetailed(before.Left - 100, before.Right + 100, true, list);
        int labelsBefore = list.Labels.Length;
        Func<GitObjectId, BisectMark> everyThirdGood = id => id.GetHashCode() % 3 == 0 ? BisectMark.Good : BisectMark.None;

        layout.ApplyBisect(_ => true, everyThirdGood);
        HistoryGlobalSearchResult? whileBisecting = layout.Search("good", CancellationToken.None);
        layout.ApplyBisect(null, null);
        layout.QueryDetailed(before.Left - 100, before.Right + 100, true, list);

        Assert.Empty(whileBisecting!.Rows);
        Assert.Equal(before, layout.GetBounds());
        Assert.Equal(labelsBefore, list.Labels.Length);
        Assert.DoesNotContain(list.Labels.ToArray().SelectMany(label => label.Pills), pill => pill.IsBisect);
    }

    private static (IReadOnlyList<HistoryCommitHeader> Headers, IReadOnlyList<GitObjectId> Tips) ManyTipsGraph(int tips)
    {
        var graph = new HistoryTestGraph();

        for (int i = 0; i < tips; i++)
        {
            graph.Add($"tip{i}", $"base{i}");
        }

        for (int i = 0; i < tips; i++)
        {
            graph.Add($"base{i}", i + 1 < tips ? [$"base{i + 1}"] : []);
        }

        return (graph.Commits, graph.Commits.Take(tips).Select(header => header.Id).ToList());
    }

    private static void AssertNoForeignNodes(HistoryGlobalDrawList list)
    {
        List<string> offenders = EdgesThroughForeignNodes(list);
        Assert.True(offenders.Count == 0, $"{offenders.Count} edges: {string.Join("; ", offenders.Take(5))}");
    }

    private static List<string> EdgesThroughForeignNodes(HistoryGlobalDrawList list)
    {
        var offenders = new List<string>();
        ILookup<double, HistoryGlobalNodeDraw> nodesByY = list.Nodes.ToArray().ToLookup(node => node.Y);

        foreach (HistoryGlobalEdgeDraw edge in list.Edges)
        {
            if (edge.IsCut)
            {
                continue;
            }

            foreach (HistoryGlobalNodeDraw node in nodesByY[edge.TravelY])
            {
                bool inside = node.X > edge.ParentX + 1 && node.X < edge.ChildX - 1;
                bool endpoint = (node.X == edge.ChildX && node.Y == edge.ChildY) || (node.X == edge.ParentX && node.Y == edge.ParentY);

                if (inside && !endpoint)
                {
                    offenders.Add($"edge {edge.ChildX:F0}->{edge.ParentX:F0} in y {edge.TravelY:F0} passes node at {node.X:F0}");
                }
            }
        }

        return offenders;
    }

    private sealed class SingleClientFactory : IGitClientFactory
    {
        private readonly IGitClient client;

        public SingleClientFactory(IGitClient client)
        {
            this.client = client;
        }

        public IGitClient Unscoped => client;

        public IGitClient For(RepoContext repo)
        {
            return client;
        }
    }

    /// <summary>Hands out header records one after the other and ignores the token, as a record reader with a full buffer does.</summary>
    private sealed class BufferedRecordsClient : IGitClient
    {
        private readonly IReadOnlyList<HistoryCommitHeader> headers;
        private readonly CancellationTokenSource cancel;
        private readonly int cancelAfter;

        public BufferedRecordsClient(IReadOnlyList<HistoryCommitHeader> headers, CancellationTokenSource cancel, int cancelAfter)
        {
            this.headers = headers;
            this.cancel = cancel;
            this.cancelAfter = cancelAfter;
        }

        public int Yielded { get; private set; }

        public Task<GitResult> RunAsync(GitRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public async IAsyncEnumerable<GitRecord> StreamAsync(GitRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();

            foreach (HistoryCommitHeader header in headers)
            {
                Yielded++;

                if (Yielded == cancelAfter)
                {
                    await cancel.CancelAsync();
                }

                yield return new GitRecord(Record(header));
            }
        }

        private static byte[] Record(HistoryCommitHeader header)
        {
            char separator = (char)HistoryLogFormat.FieldSeparator;
            string parents = string.Join(' ', header.Parents.Select(parent => parent.ToString()));
            return Encoding.UTF8.GetBytes(string.Join(separator, header.Id.ToString(), parents, header.AuthorName, header.AuthorEmail, header.AuthorTimeUnix, header.CommitterName, header.CommitterEmail, header.CommitterTimeUnix, header.Subject));
        }
    }
}
