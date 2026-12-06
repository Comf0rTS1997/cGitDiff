using cGitDiff.Bisect;
using cGitDiff.Compare;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Menus;
using cGitDiff.Tests.History;
using cGitDiff.Tests.Shell;
using cGitDiff.Windowing;

namespace cGitDiff.Tests.Bisect;

/// <summary>"Bisect from here to <branch>…" in the details pane's menu, with the real details view model and the real contributor.</summary>
public sealed class BisectDetailsMenuTests : IDisposable
{
    private readonly BisectControllerHost bisect = new();
    private readonly HistoryTestHost history = new(new HistoryTestGraph().Add("m", "b", "s").Add("b", "a").Add("s", "a").Add("a").Commits);
    private readonly HistoryDetailsViewModel details;

    public BisectDetailsMenuTests()
    {
        history.Logs.IsAncestor = HistoryTestAncestry.Over(history.Commits);
        history.Refs.Refs = new RepoRefs([], [], [], new RepoHeadInfo("main", Id("b")), null);
        bisect.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));
        var contributor = new BisectCommitMenuContributor(bisect.Session, bisect.Controller, bisect.Monitor, new WindowingPageAccess());
        var menu = new HistoryCommitMenu(history.Actions, history.Gate, [contributor]);
        var loader = new HistoryRepoInfoLoader(history.Refs, history.Worktrees, history.Remote);
        details = new HistoryDetailsViewModel(history.Logs, history.Diffs, history.Details.Diff, history.Gate, loader, history.Actions, menu, new MenuFileAggregator([]), new CompareLauncher(history.Windows, history.Workspace, history.Logs, new CompareWindowRegistry()));
    }

    public void Dispose()
    {
        history.Dispose();
        bisect.Dispose();
    }

    [Fact]
    public async Task An_ancestor_of_head_offers_the_bisect_from_here_entry()
    {
        await details.ShowCommitAsync(history.Repo, Id("a"));

        Assert.Contains("Bisect from here to main…", Headers());
    }

    [Theory]
    [InlineData("s")]
    [InlineData("m")]
    [InlineData("b")]
    public async Task A_commit_that_is_not_an_ancestor_of_head_or_is_head_itself_does_not(string shown)
    {
        await details.ShowCommitAsync(history.Repo, Id(shown));

        Assert.DoesNotContain(Headers(), header => header.StartsWith("Bisect from here", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_entry_follows_the_commit_the_pane_shows()
    {
        await details.ShowCommitAsync(history.Repo, Id("a"));
        Assert.Contains("Bisect from here to main…", Headers());

        await details.ShowCommitAsync(history.Repo, Id("s"));

        Assert.DoesNotContain(Headers(), header => header.StartsWith("Bisect from here", StringComparison.Ordinal));
    }

    private static GitObjectId Id(string name) => HistoryTestGraph.IdOf(name);

    private IReadOnlyList<string> Headers()
    {
        return details.BuildMoreMenu().Where(item => !item.IsSeparator).Select(item => item.Header).ToList();
    }
}
