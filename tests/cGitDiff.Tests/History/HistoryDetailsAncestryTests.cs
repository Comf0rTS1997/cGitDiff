using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;

namespace cGitDiff.Tests.History;

/// <summary>Answers "is this an ancestor of that" over a test graph, the way git would.</summary>
public static class HistoryTestAncestry
{
    public static Func<GitObjectId, GitObjectId, bool> Over(IReadOnlyList<HistoryCommitHeader> commits)
    {
        Dictionary<GitObjectId, HistoryCommitHeader> byId = commits.ToDictionary(commit => commit.Id);

        return (ancestor, descendant) =>
        {
            var seen = new HashSet<GitObjectId>();
            var pending = new Stack<GitObjectId>([descendant]);

            while (pending.TryPop(out GitObjectId current))
            {
                if (current == ancestor)
                {
                    return true;
                }

                if (seen.Add(current) && byId.TryGetValue(current, out HistoryCommitHeader? header))
                {
                    header.Parents.ToList().ForEach(pending.Push);
                }
            }

            return false;
        };
    }
}

/// <summary>The details pane's commit menu hands its contributors a real answer to "is this an ancestor of HEAD", as the Graph menu does.</summary>
public sealed class HistoryDetailsAncestryTests
{
    private static GitObjectId Id(string name) => HistoryTestGraph.IdOf(name);

    private static IReadOnlyList<HistoryCommitHeader> MergedHistory()
    {
        return new HistoryTestGraph().Add("m", "b", "s").Add("b", "a").Add("s", "a").Add("a").Commits;
    }

    private static async Task<HistoryTestHost> HostAtAsync(string head)
    {
        var host = new HistoryTestHost(MergedHistory());
        host.Logs.IsAncestor = HistoryTestAncestry.Over(host.Commits);
        host.Refs.Refs = new RepoRefs([], [], [], new RepoHeadInfo("main", Id(head)), null);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        return host;
    }

    [Theory]
    [InlineData("a", true)]
    [InlineData("b", true)]
    [InlineData("s", false)]
    [InlineData("m", false)]
    public async Task The_menu_context_says_whether_the_shown_commit_is_an_ancestor_of_head(string shown, bool expected)
    {
        using HistoryTestHost host = await HostAtAsync("b");
        await host.Details.ShowCommitAsync(host.Repo, Id(shown));

        host.Details.BuildMoreMenu();

        Func<GitObjectId, bool> isAncestor = host.CommitContributor.Contexts[^1].IsAncestorOfHead!;
        Assert.Equal(expected, isAncestor(Id(shown)));
    }

    [Fact]
    public async Task The_answer_follows_the_commit_the_pane_shows_next()
    {
        using HistoryTestHost host = await HostAtAsync("b");
        await host.Details.ShowCommitAsync(host.Repo, Id("a"));
        await host.Details.ShowCommitAsync(host.Repo, Id("s"));

        host.Details.BuildMoreMenu();

        Assert.False(host.CommitContributor.Contexts[^1].IsAncestorOfHead!(Id("s")));
    }

    [Fact]
    public async Task Without_a_head_nothing_is_an_ancestor()
    {
        using var host = new HistoryTestHost(MergedHistory());
        host.Refs.Refs = new RepoRefs([], [], [], new RepoHeadInfo(null, default), null);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        await host.Details.ShowCommitAsync(host.Repo, Id("a"));

        host.Details.BuildMoreMenu();

        Assert.False(host.CommitContributor.Contexts[^1].IsAncestorOfHead!(Id("a")));
    }

    [Fact]
    public async Task A_cleared_pane_and_a_comparison_build_no_menu()
    {
        using HistoryTestHost host = await HostAtAsync("b");
        await host.Details.ShowCommitAsync(host.Repo, Id("a"));
        host.Details.Clear();

        Assert.Empty(host.Details.BuildMoreMenu());
    }
}
