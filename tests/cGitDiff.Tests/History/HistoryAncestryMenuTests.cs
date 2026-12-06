using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;

namespace cGitDiff.Tests.History;

/// <summary>The Graph hands every commit menu a cheap answer to "is this an ancestor of HEAD", built from the loaded commits.</summary>
public sealed class HistoryAncestryMenuTests
{
    private static GitObjectId Id(string name) => HistoryTestGraph.IdOf(name);

    private static IReadOnlyList<HistoryCommitHeader> MergedHistory()
    {
        return new HistoryTestGraph().Add("m", "b", "s").Add("b", "a").Add("s", "a").Add("a").Commits;
    }

    [Fact]
    public async Task The_menu_context_tells_an_ancestor_of_head_from_a_commit_on_a_side_line()
    {
        using var host = new HistoryTestHost(MergedHistory());
        host.Refs.Refs = new RepoRefs([], [], [], new RepoHeadInfo("main", Id("b")), null);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.Count == 4);

        host.Model.BuildCommitMenu((HistoryRowViewModel)host.Model.Rows[3]!);
        host.Model.BuildCommitMenu((HistoryRowViewModel)host.Model.Rows[2]!);

        Func<GitObjectId, bool> isAncestor = host.CommitContributor.Contexts[0].IsAncestorOfHead!;
        Assert.True(isAncestor(Id("a")));
        Assert.True(isAncestor(Id("b")));
        Assert.False(isAncestor(Id("s")));
        Assert.False(isAncestor(Id("m")));
    }

    [Fact]
    public async Task A_filtered_view_gives_no_answer_so_the_entry_stays_and_the_click_checks()
    {
        using var host = new HistoryTestHost(MergedHistory());
        host.Refs.Refs = new RepoRefs([], [], [], new RepoHeadInfo("main", Id("b")), null);
        host.Model.SearchText = "a";
        await host.Model.ActivateAsync(null, CancellationToken.None);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.Count > 0 && host.Model.IsFiltered);

        host.Model.BuildCommitMenu((HistoryRowViewModel)host.Model.Rows[0]!);

        Assert.Null(host.CommitContributor.Contexts[0].IsAncestorOfHead);
    }
}
