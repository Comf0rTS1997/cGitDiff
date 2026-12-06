using System.Windows.Controls;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.History;

public sealed partial class HistoryPageLayoutTests
{
    [Fact]
    public Task A_reload_scrolling_the_list_back_to_the_selection_leaves_closed_details_closed() => wpf.RunAsync(async () =>
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(40));
        host.Refs.Refs = HeadAt("c0");
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var page = new HistoryPage { DataContext = host.Model };
        await LayOutAsync(page);
        var list = (ListBox)page.FindName("RowsList");
        list.SelectedIndex = 2;
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c2");
        host.Model.CloseDetails();

        host.Refs.Refs = HeadAt("c5");
        host.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await HistoryTestHost.WaitUntilAsync(() => host.Logs.Queries.Count == 2 && host.Model.SelectedCommit == 2);
        await LayOutAsync(page);
        await Task.Delay(100);

        Assert.False(host.Model.IsDetailsOpen);
        Assert.Equal(2, list.SelectedIndex);
    });

    private static RepoRefs HeadAt(string commit)
    {
        return new RepoRefs([], [], [], new RepoHeadInfo("main", HistoryTestGraph.IdOf(commit)), null);
    }
}
