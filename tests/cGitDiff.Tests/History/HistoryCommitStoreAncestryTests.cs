using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryCommitStoreAncestryTests
{
    private static GitObjectId Id(string name) => HistoryTestGraph.IdOf(name);

    private static HistoryCommitStore Merged()
    {
        // m merges main line b and side branch s; both continue to the root a.
        return new HistoryTestGraph().Add("m", "b", "s").Add("b", "a").Add("s", "a").Add("a").Add("other").ToStore();
    }

    [Fact]
    public void A_commit_is_its_own_ancestor_and_so_is_every_commit_on_a_parent_chain()
    {
        HistoryCommitStore store = Merged();

        Assert.Equal(HistoryAncestry.Yes, store.IsAncestorOrSelf(Id("m"), Id("m")));
        Assert.Equal(HistoryAncestry.Yes, store.IsAncestorOrSelf(Id("a"), Id("m")));
        Assert.Equal(HistoryAncestry.Yes, store.IsAncestorOrSelf(Id("s"), Id("m")));
    }

    [Fact]
    public void A_commit_on_another_line_or_a_descendant_is_not_an_ancestor()
    {
        HistoryCommitStore store = Merged();

        Assert.Equal(HistoryAncestry.No, store.IsAncestorOrSelf(Id("other"), Id("m")));
        Assert.Equal(HistoryAncestry.No, store.IsAncestorOrSelf(Id("s"), Id("b")));
        Assert.Equal(HistoryAncestry.No, store.IsAncestorOrSelf(Id("m"), Id("a")));
    }

    [Fact]
    public void A_commit_that_is_not_loaded_gives_no_answer()
    {
        HistoryCommitStore store = Merged();

        Assert.Equal(HistoryAncestry.Unknown, store.IsAncestorOrSelf(Id("missing"), Id("m")));
        Assert.Equal(HistoryAncestry.Unknown, store.IsAncestorOrSelf(Id("a"), Id("missing")));
    }

    [Fact]
    public void A_partly_loaded_history_still_answers_for_commits_before_the_gap_in_topological_order()
    {
        var graph = new HistoryTestGraph().Add("c", "b").Add("b", "a").Add("a", "root");
        var store = new HistoryCommitStore();
        store.Append(graph.Commits.Take(3).ToArray());

        Assert.Equal(HistoryAncestry.Yes, store.IsAncestorOrSelf(Id("b"), Id("c")));
        Assert.Equal(HistoryAncestry.No, store.IsAncestorOrSelf(Id("c"), Id("b")));
    }

    [Fact]
    public void Without_topological_order_a_missing_parent_leaves_the_answer_open()
    {
        var store = new HistoryCommitStore();
        var graph = new HistoryTestGraph().Add("old", "ancient").Add("new", "old");
        store.Append([graph.Commits[0], graph.Commits[1]]);
        Assert.False(store.IsIndexOrderTopological);

        Assert.Equal(HistoryAncestry.Yes, store.IsAncestorOrSelf(Id("old"), Id("new")));
        Assert.Equal(HistoryAncestry.Unknown, store.IsAncestorOrSelf(Id("new"), Id("old")));
    }

    [Fact]
    public void Walking_a_hundred_thousand_commit_line_is_one_pass()
    {
        HistoryCommitStore store = new HistoryTestGraph().Fill(HistoryTestGraph.Linear(100_000)).ToStore();

        Assert.Equal(HistoryAncestry.Yes, store.IsAncestorOrSelf(Id("c99999"), Id("c0")));
        Assert.Equal(HistoryAncestry.No, store.IsAncestorOrSelf(Id("c0"), Id("c99999")));
    }
}
