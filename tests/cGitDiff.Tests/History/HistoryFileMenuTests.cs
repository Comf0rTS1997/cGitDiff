using cGitDiff.Core.Diff;
using cGitDiff.History;
using cGitDiff.Menus;

namespace cGitDiff.Tests.History;

/// <summary>The files of the details pane have a context menu that every file menu contributor adds to, with the commit as the source.</summary>
public sealed class HistoryFileMenuTests
{
    private static GitObjectId Id(string name) => HistoryTestGraph.IdOf(name);

    private static DiffFileChange Change(string path, DiffFileChangeStatus status)
    {
        return new DiffFileChange(path, null, status, false, null, null, 1, 0);
    }

    [Fact]
    public async Task A_file_of_a_commit_gets_the_menu_of_the_contributors_with_that_commit_as_source()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(3));
        host.Logs.Files.Add(Change("src/a.cs", DiffFileChangeStatus.Modified));
        await host.Details.ShowCommitAsync(host.Repo, Id("c1"));

        var items = host.Details.BuildFileMenu(host.Details.Files[0]);

        Assert.Equal(["Contributed"], items.Select(item => item.Header));
        MenuFileContext context = Assert.Single(host.FileContributor.Contexts);
        Assert.Equal(["src/a.cs"], context.Paths);
        Assert.Equal(MenuFileSource.Commit(Id("c1")), context.Source);
    }

    [Fact]
    public async Task A_file_of_a_comparison_uses_the_newer_commit_as_source()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(3));
        host.Diffs.Changes.Add(Change("b.txt", DiffFileChangeStatus.Added));
        await host.Details.ShowComparisonAsync(host.Repo, Id("c2"), Id("c0"));

        host.Details.BuildFileMenu(host.Details.Files[0]);

        Assert.Equal(MenuFileSource.Commit(Id("c0")), Assert.Single(host.FileContributor.Contexts).Source);
    }

    [Fact]
    public void Without_a_shown_commit_there_is_no_menu()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(3));

        Assert.Empty(host.Details.BuildFileMenu(new HistoryFileRow(Change("a.txt", DiffFileChangeStatus.Modified))));
    }
}
