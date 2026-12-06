using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryCommitStoreTests
{
    [Fact]
    public void Ids_round_trip_through_their_indices()
    {
        HistoryCommitStore store = new HistoryTestGraph().Add("c", "b").Add("b", "a").Add("a").ToStore();

        Assert.Equal(3, store.Count);

        foreach (string name in new[] { "c", "b", "a" })
        {
            Assert.True(store.TryGetIndex(HistoryTestGraph.IdOf(name), out int index));
            Assert.Equal(HistoryTestGraph.IdOf(name), store.IdOf(index));
            Assert.Equal(name, store.SubjectOf(index));
        }

        Assert.False(store.TryGetIndex(HistoryTestGraph.IdOf("missing"), out _));
    }

    [Fact]
    public void Parents_that_arrive_later_are_linked_when_they_show_up()
    {
        var store = new HistoryCommitStore();
        var graph = new HistoryTestGraph().Add("c", "b").Add("b", "a").Add("a");

        store.Append(graph.Commits.Take(1).ToArray());
        Assert.Equal([HistoryCommitStore.MissingParent], store.ParentsOf(0).ToArray());
        Assert.Equal(1, store.UnresolvedParentCount);

        store.Append(graph.Commits.Skip(1).ToArray());
        Assert.Equal([1], store.ParentsOf(0).ToArray());
        Assert.Equal([2], store.ParentsOf(1).ToArray());
        Assert.Empty(store.ParentsOf(2).ToArray());
        Assert.Equal(0, store.UnresolvedParentCount);
    }

    [Fact]
    public void Children_are_listed_from_the_parent_side()
    {
        HistoryCommitStore store = new HistoryTestGraph().Add("m", "a", "b").Add("a", "r").Add("b", "r").Add("r").ToStore();
        int root = store.TryGetIndex(HistoryTestGraph.IdOf("r"), out int found) ? found : -1;

        List<int> children = [];

        foreach (int child in store.ChildrenOf(root))
        {
            children.Add(child);
        }

        Assert.Equal([1, 2], children.Order().ToArray());
        Assert.Empty(StoreChildren(store, 0));
    }

    [Fact]
    public void A_commit_that_is_already_stored_is_skipped()
    {
        var store = new HistoryCommitStore();
        var graph = new HistoryTestGraph().Add("b", "a").Add("a");

        Assert.Equal(2, store.Append(graph.Commits.ToArray()));
        Assert.Equal(0, store.Append(graph.Commits.ToArray()));
        Assert.Equal(2, store.Count);
    }

    [Fact]
    public void Each_batch_raises_the_appended_event_with_its_index_range()
    {
        var store = new HistoryCommitStore();
        var graph = new HistoryTestGraph().Add("d", "c").Add("c", "b").Add("b", "a").Add("a");
        List<(int First, int Count)> ranges = [];
        store.Appended += (_, args) => ranges.Add((args.FirstIndex, args.Count));

        store.Append(graph.Commits.Take(3).ToArray());
        store.Append(graph.Commits.Skip(3).ToArray());
        store.Append(graph.Commits.Skip(3).ToArray());

        Assert.Equal([(0, 3), (3, 1)], ranges);
        Assert.Equal(2, store.Version);
    }

    [Fact]
    public void Index_order_is_the_topo_order_while_streams_arrive_in_git_order()
    {
        HistoryCommitStore store = new HistoryTestGraph().Add("c", "b").Add("b", "a").Add("a").ToStore();

        Assert.True(store.IsIndexOrderTopological);
        Assert.Equal([0, 1, 2], store.TopoOrder.ToArray());
    }

    [Fact]
    public void A_root_appended_after_its_parent_is_ordered_before_it_without_rebuilding_the_store()
    {
        var store = new HistoryCommitStore();
        var mainLine = new HistoryTestGraph().Add("b", "a").Add("a");
        var lost = new HistoryTestGraph().Add("lost", "a");
        store.Append(mainLine.Commits.ToArray());
        store.Append(lost.Commits.ToArray());

        int a = IndexOf(store, "a");
        int lostIndex = IndexOf(store, "lost");
        int[] order = store.TopoOrder.ToArray();

        Assert.False(store.IsIndexOrderTopological);
        Assert.Equal(3, order.Length);
        Assert.True(Array.IndexOf(order, lostIndex) < Array.IndexOf(order, a));
        Assert.Equal([a], store.ParentsOf(lostIndex).ToArray());
        Assert.Equal(2, StoreChildren(store, a).Count);
    }

    [Fact]
    public void Authors_are_shared_between_commits()
    {
        HistoryCommitStore store = new HistoryTestGraph().Add("c", "b").Add("b", "a").Add("a").ToStore();

        Assert.Equal(1, store.DistinctAuthorCount);
        Assert.Equal("Test User", store.AuthorNameOf(1));
        Assert.Equal("test@example.com", store.AuthorEmailOf(1));
        Assert.Equal(store.AuthorKeyOf(0), store.AuthorKeyOf(2));
    }

    [Fact]
    public void A_header_read_back_equals_the_one_that_went_in()
    {
        var graph = new HistoryTestGraph().Add("m", "a", "b").Add("a").Add("b");
        HistoryCommitStore store = graph.ToStore();

        HistoryCommitHeader back = store.GetHeader(0);

        Assert.Equal(graph.Commits[0].Id, back.Id);
        Assert.Equal(graph.Commits[0].Parents.ToArray(), back.Parents.ToArray());
        Assert.Equal(graph.Commits[0].Subject, back.Subject);
        Assert.Equal(graph.Commits[0].AuthorTimeUnix, back.AuthorTimeUnix);
        Assert.True(back.IsMerge);
    }

    [Fact]
    public void The_snapshot_holds_parents_children_and_topo_order_as_index_arrays()
    {
        HistoryCommitStore store = new HistoryTestGraph().Add("m", "a", "b").Add("a", "r").Add("b", "r").Add("r").ToStore();

        HistoryCommitSnapshot snapshot = store.CreateSnapshot();
        int root = IndexOf(store, "r");

        Assert.Equal(4, snapshot.Count);
        Assert.Equal([1, 2], snapshot.ParentsOf(0).ToArray());
        Assert.Equal([1, 2], snapshot.ChildrenOf(root).ToArray());
        Assert.Equal(snapshot.Count + 1, snapshot.ParentOffsets.Length);
        Assert.Equal(snapshot.Count + 1, snapshot.ChildOffsets.Length);
        Assert.Equal([0, 1, 2, 3], snapshot.TopoOrder.ToArray());
    }

    [Fact]
    public void The_snapshot_does_not_change_when_the_store_keeps_growing()
    {
        var store = new HistoryCommitStore();
        var graph = new HistoryTestGraph().Add("c", "b").Add("b", "a").Add("a");
        store.Append(graph.Commits.Take(1).ToArray());
        HistoryCommitSnapshot snapshot = store.CreateSnapshot();

        store.Append(graph.Commits.Skip(1).ToArray());

        Assert.Equal(1, snapshot.Count);
        Assert.Equal([HistoryCommitStore.MissingParent], snapshot.ParentsOf(0).ToArray());
        Assert.True(snapshot.Version < store.Version);
    }

    [Fact]
    public void An_index_outside_the_store_is_rejected()
    {
        HistoryCommitStore store = new HistoryTestGraph().Add("a").ToStore();

        Assert.Throws<ArgumentOutOfRangeException>(() => store.IdOf(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.SubjectOf(-1));
    }

    private static int IndexOf(HistoryCommitStore store, string name)
    {
        Assert.True(store.TryGetIndex(HistoryTestGraph.IdOf(name), out int index));
        return index;
    }

    private static List<int> StoreChildren(HistoryCommitStore store, int index)
    {
        List<int> children = [];

        foreach (int child in store.ChildrenOf(index))
        {
            children.Add(child);
        }

        return children;
    }
}
