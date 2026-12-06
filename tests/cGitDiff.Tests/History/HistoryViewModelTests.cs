using cGitDiff.Core.Bisect;
using cGitDiff.Core.Diff;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Tests.Shell;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.History;

public sealed class HistoryViewModelTests
{
    private static HistoryTestHost Host(int commits)
    {
        return new HistoryTestHost(HistoryTestGraph.Linear(commits));
    }

    private static HistoryRowViewModel RowAt(HistoryViewModel model, int row)
    {
        return (HistoryRowViewModel)model.Rows[row]!;
    }

    private static RepoRefs HeadAt(string commit)
    {
        return new RepoRefs([], [], [], new RepoHeadInfo("main", HistoryTestGraph.IdOf(commit)), null);
    }

    [Fact]
    public async Task The_first_page_shows_at_once_and_more_pages_follow_the_scroll()
    {
        using HistoryTestHost host = Host(1200);

        await host.Model.ActivateAsync(null, CancellationToken.None);

        Assert.Equal(CommitBatchSize, host.Model.Rows.Count);
        Assert.False(host.Model.IsLoading);
        await Task.Delay(100);
        Assert.Equal(1, host.Logs.BatchesPulled);

        host.Model.NotifyViewport(480);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.Count == 2 * CommitBatchSize);
        Assert.Equal(2, host.Logs.BatchesPulled);

        host.Model.NotifyViewport(990);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.Count == 1200);
        await host.Model.LoadTask;
        Assert.Equal("1,200 commits", host.Model.StatusText);
    }

    [Fact]
    public async Task The_page_asks_for_a_commit_graph_after_the_first_page_unless_the_setting_is_off()
    {
        using HistoryTestHost host = Host(40);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        await HistoryTestHost.WaitUntilAsync(() => host.CommitGraph.Calls == 1);

        using HistoryTestHost quiet = Host(40);
        quiet.Settings.Store.Update<HistorySettings>(settings => settings with { WriteCommitGraph = false });
        await quiet.Model.ActivateAsync(null, CancellationToken.None);
        await quiet.Model.LoadTask;
        await Task.Delay(100);

        Assert.Equal(1, host.CommitGraph.Calls);
        Assert.Equal(0, quiet.CommitGraph.Calls);
    }

    [Fact]
    public async Task A_dirty_worktree_adds_the_uncommitted_row_and_clicking_it_opens_changes()
    {
        using HistoryTestHost host = Host(20);
        host.Status.Changes = 3;

        await host.Model.ActivateAsync(null, CancellationToken.None);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.LeadingRows == 1);

        HistoryRowViewModel top = RowAt(host.Model, 0);
        Assert.True(top.IsUncommitted);
        Assert.Equal("Uncommitted changes in this worktree (3)", top.Subject);
        Assert.Equal(21, host.Model.Rows.Count);

        host.Model.SelectRow(top);

        Assert.Equal(WorkspacePageKeys.Changes, host.Navigator.Navigations.Single().Key);
        Assert.False(host.Model.IsDetailsOpen);
    }

    [Fact]
    public async Task Selecting_a_commit_opens_the_details_with_that_commit()
    {
        using HistoryTestHost host = Host(50);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        Assert.False(host.Model.IsDetailsOpen);

        host.Model.SelectRow(RowAt(host.Model, 2));
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c2");

        Assert.True(host.Model.IsDetailsOpen);
        Assert.True(RowAt(host.Model, 2).IsSelected);
        Assert.Equal(HistoryTestGraph.IdOf("c2"), host.Details.CommitId);
        Assert.Equal([HistoryTestGraph.IdOf("c3")], host.Details.Parents.Select(parent => parent.Id).ToArray());
        Assert.Equal("body of c2", host.Details.Body);
    }

    [Fact]
    public async Task Ctrl_click_on_a_second_commit_compares_the_two_older_to_newer()
    {
        using HistoryTestHost host = Host(50);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Model.SelectRow(RowAt(host.Model, 2));
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c2");

        host.Model.CompareWithRow(RowAt(host.Model, 10));
        await HistoryTestHost.WaitUntilAsync(() => host.Details.IsComparison && !host.Details.IsLoading);

        Assert.True(RowAt(host.Model, 10).IsCompared);
        Assert.StartsWith("Comparing ", host.Details.Title, StringComparison.Ordinal);
        Assert.Contains(host.Diffs.Requested, target => target is DiffTarget.CommitRange { ThreeDot: false } range
            && range.From == HistoryTestGraph.IdOf("c10").ToString()
            && range.To == HistoryTestGraph.IdOf("c2").ToString());
    }

    [Fact]
    public async Task A_plain_click_after_a_comparison_goes_back_to_one_commit()
    {
        using HistoryTestHost host = Host(50);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Model.SelectRow(RowAt(host.Model, 2));
        host.Model.CompareWithRow(RowAt(host.Model, 10));
        await HistoryTestHost.WaitUntilAsync(() => host.Details.IsComparison);

        host.Model.SelectRow(RowAt(host.Model, 5));
        await HistoryTestHost.WaitUntilAsync(() => !host.Details.IsComparison && host.Details.Title == "c5");

        Assert.Equal(HistoryRowViewModel.NoCommit, host.Model.ComparedCommit);
        Assert.False(RowAt(host.Model, 10).IsCompared);
        Assert.False(RowAt(host.Model, 2).IsSelected);
    }

    [Fact]
    public async Task Closing_the_details_hides_the_pane_and_keeps_the_selection()
    {
        using HistoryTestHost host = Host(20);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Model.SelectRow(RowAt(host.Model, 1));

        host.Details.CloseCommand.Execute(null);

        Assert.False(host.Model.IsDetailsOpen);
        Assert.True(RowAt(host.Model, 1).IsSelected);
    }

    [Fact]
    public async Task Clicking_the_selected_commit_again_after_closing_the_details_opens_them_again()
    {
        using HistoryTestHost host = Host(20);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Model.SelectRow(RowAt(host.Model, 1));
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c1");
        host.Details.CloseCommand.Execute(null);
        Assert.False(host.Model.IsDetailsOpen);
        Assert.Equal(string.Empty, host.Details.Title);

        host.Model.SelectRow(RowAt(host.Model, 1));
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c1");

        Assert.True(host.Model.IsDetailsOpen);
        Assert.Equal(HistoryTestGraph.IdOf("c1"), host.Details.CommitId);
    }

    [Fact]
    public async Task A_reload_after_a_refs_change_keeps_closed_details_closed_and_the_selection_in_place()
    {
        using HistoryTestHost host = Host(40);
        host.Refs.Refs = HeadAt("c0");
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Model.SelectRow(RowAt(host.Model, 2));
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c2");
        host.Details.CloseCommand.Execute(null);

        host.Refs.Refs = HeadAt("c5");
        host.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await HistoryTestHost.WaitUntilAsync(() => host.Logs.Queries.Count == 2 && host.Model.SelectedCommit == 2);
        await Task.Delay(100);

        Assert.False(host.Model.IsDetailsOpen);
        Assert.Equal(string.Empty, host.Details.Title);
        Assert.True(RowAt(host.Model, 2).IsSelected);
    }

    [Fact]
    public async Task A_reload_after_a_refs_change_keeps_open_details_open_on_the_same_commit()
    {
        using HistoryTestHost host = Host(40);
        host.Refs.Refs = HeadAt("c0");
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Model.SelectRow(RowAt(host.Model, 2));
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c2");

        host.Refs.Refs = HeadAt("c5");
        host.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await HistoryTestHost.WaitUntilAsync(() => host.Logs.Queries.Count == 2 && host.Model.SelectedCommit == 2);
        await Task.Delay(100);

        Assert.True(host.Model.IsDetailsOpen);
        Assert.Equal(HistoryTestGraph.IdOf("c2"), host.Details.CommitId);
    }

    [Fact]
    public async Task Starting_a_bisect_reloads_without_reopening_closed_details()
    {
        using HistoryTestHost host = Host(40);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Model.SelectRow(RowAt(host.Model, 2));
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c2");
        host.Details.CloseCommand.Execute(null);

        host.Bisect.Activate(true);
        await HistoryTestHost.WaitUntilAsync(() => host.Logs.Queries.Count == 2 && host.Model.SelectedCommit == 2);
        await Task.Delay(100);

        Assert.False(host.Model.IsDetailsOpen);
    }

    [Fact]
    public async Task A_page_request_still_opens_the_details_after_a_reload_that_left_them_closed()
    {
        using HistoryTestHost host = Host(40);
        host.Refs.Refs = HeadAt("c0");
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Model.SelectRow(RowAt(host.Model, 2));
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c2");
        host.Details.CloseCommand.Execute(null);
        host.Model.Deactivate();

        await host.Model.ActivateAsync(new HistoryPageRequest(HistoryTestGraph.IdOf("c7"), null), CancellationToken.None);
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c7");

        Assert.True(host.Model.IsDetailsOpen);
    }

    [Fact]
    public async Task Clicking_the_selected_commit_while_its_details_are_open_does_not_load_them_again()
    {
        using HistoryTestHost host = Host(20);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Model.SelectRow(RowAt(host.Model, 1));
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c1");
        int loads = host.Logs.DetailRequests.Count;

        host.Model.SelectRow(RowAt(host.Model, 1));
        await Task.Delay(50);

        Assert.Equal(loads, host.Logs.DetailRequests.Count);
    }

    [Fact]
    public async Task Changing_the_scope_cancels_the_running_stream_and_loads_again_with_all_refs()
    {
        using HistoryTestHost host = Host(1200);
        await host.Model.ActivateAsync(null, CancellationToken.None);

        host.Model.SetScopeCommand.Execute(HistoryScopeKind.AllRefs);
        await HistoryTestHost.WaitUntilAsync(() => host.Logs.Queries.Count == 2 && host.Model.Rows.Count > 0);

        await HistoryTestHost.WaitUntilAsync(() => host.Logs.Cancelled >= 1);
        Assert.Equal(HistoryLogScope.Head, host.Logs.Queries[0].Scope);
        Assert.Equal(HistoryLogScope.AllRefs, host.Logs.Queries[1].Scope);
    }

    [Fact]
    public async Task A_search_runs_in_git_and_hides_the_graph_and_the_uncommitted_row()
    {
        using HistoryTestHost host = Host(60);
        host.Status.Changes = 2;
        await host.Model.ActivateAsync(null, CancellationToken.None);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.LeadingRows == 1);

        host.Model.SearchText = "needle";
        await host.Model.SearchNowCommand.ExecuteAsync(null);

        Assert.Equal("needle", host.Logs.Queries[^1].Grep);
        Assert.True(host.Model.IsFiltered);
        Assert.Equal(0, host.Model.Rows.LeadingRows);
    }

    [Fact]
    public async Task Searching_for_a_commit_id_selects_that_commit_without_filtering()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(60), new ManualTimeProvider());
        await host.Model.ActivateAsync(null, CancellationToken.None);
        string prefix = HistoryTestGraph.IdOf("c7").ToString()[..8];

        host.Model.SearchText = prefix;
        await host.Model.SearchNowCommand.ExecuteAsync(null);

        Assert.Equal(7, host.Model.SelectedCommit);

        Assert.Null(host.Logs.Queries[^1].Grep);
        Assert.False(host.Model.IsFiltered);
        Assert.True(host.Model.IsDetailsOpen);
    }

    [Fact]
    public async Task The_author_dropdown_lists_the_authors_and_filters_in_git()
    {
        using HistoryTestHost host = Host(30);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        Assert.Equal([HistoryViewModel.AnyAuthorText, "Test User"], host.Model.Authors.ToArray());

        host.Model.SelectedAuthor = "Test User";
        await HistoryTestHost.WaitUntilAsync(() => host.Logs.Queries.Count == 2);

        Assert.Equal("Test User", host.Logs.Queries[1].Author);
    }

    [Fact]
    public async Task Going_to_a_commit_that_is_not_loaded_pulls_pages_until_it_arrives()
    {
        using HistoryTestHost host = Host(1500);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        Assert.Equal(CommitBatchSize, host.Model.Rows.Count);

        bool found = await host.Model.GoToCommitAsync(HistoryTestGraph.IdOf("c1200"));

        Assert.True(found);
        Assert.Equal(1200, host.Model.SelectedCommit);
        Assert.True(host.Model.Rows.Count >= 1201);
    }

    [Fact]
    public async Task Going_to_a_commit_the_view_does_not_contain_reports_it()
    {
        using HistoryTestHost host = Host(40);
        await host.Model.ActivateAsync(null, CancellationToken.None);

        bool found = await host.Model.GoToCommitAsync(HistoryTestGraph.IdOf("elsewhere"));

        Assert.False(found);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Text.Contains("not part of this view", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_page_request_selects_its_commit_after_the_first_page()
    {
        using HistoryTestHost host = Host(80);

        await host.Model.ActivateAsync(new HistoryPageRequest(HistoryTestGraph.IdOf("c9"), null), CancellationToken.None);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.SelectedCommit == 9);

        Assert.True(host.Model.IsDetailsOpen);
    }

    [Fact]
    public async Task The_view_and_scope_choices_are_remembered_per_worktree()
    {
        using HistoryTestHost host = Host(20);
        await host.Model.ActivateAsync(null, CancellationToken.None);

        host.Model.SetViewCommand.Execute(HistoryViewKind.Graph);
        host.Model.SetScopeCommand.Execute(HistoryScopeKind.AllRefs);
        host.Model.DetailsHeight = 410;

        using HistoryTestHost revisit = host.Revisit();
        await revisit.Model.ActivateAsync(null, CancellationToken.None);

        Assert.Equal(HistoryViewKind.Graph, revisit.Model.ViewKind);
        Assert.Equal(HistoryScopeKind.AllRefs, revisit.Model.Scope);
        Assert.Equal(410, revisit.Model.DetailsHeight);
    }

    [Fact]
    public async Task Without_a_stored_choice_the_settings_default_the_view_to_global()
    {
        using HistoryTestHost host = Host(20);

        await host.Model.ActivateAsync(null, CancellationToken.None);

        Assert.Equal(HistoryViewKind.Global, host.Model.ViewKind);
        Assert.True(host.Model.IsGraphShown);
    }

    [Fact]
    public async Task A_bisect_forces_all_refs_tints_the_range_and_fades_the_rest()
    {
        using HistoryTestHost host = Host(40);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Bisect.Range.Add(HistoryTestGraph.IdOf("c3"));
        host.Bisect.Marks[HistoryTestGraph.IdOf("c3")] = BisectMark.Testing;

        host.Bisect.Activate(true);
        await HistoryTestHost.WaitUntilAsync(() => host.Logs.Queries.Count == 2);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.Count > 3);

        Assert.Equal(HistoryLogScope.AllRefs, host.Logs.Queries[1].Scope);
        Assert.False(host.Model.IsScopeEditable);
        Assert.Equal(HistoryBisectRowState.InRange, RowAt(host.Model, 3).BisectState);
        Assert.Equal(HistoryBisectRowState.OutOfRange, RowAt(host.Model, 4).BisectState);
        Assert.Equal(HistoryRefPillKind.BisectTesting, RowAt(host.Model, 3).VisiblePills[0].Kind);
    }

    [Fact]
    public async Task A_refs_refresh_that_adds_a_label_to_a_loaded_commit_does_not_reload_the_log()
    {
        using HistoryTestHost host = Host(40);
        var head = new RepoHeadInfo("main", HistoryTestGraph.IdOf("c0"));
        host.Refs.Refs = new RepoRefs([], [], [], head, null);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        HistoryRowViewModel row = RowAt(host.Model, 5);
        Assert.Empty(row.VisiblePills);

        GitObjectId target = HistoryTestGraph.IdOf("c5");
        host.Refs.Refs = new RepoRefs([], [], [new TagInfo("v1", target, target, false, string.Empty, DateTimeOffset.UnixEpoch)], head, null);
        host.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await HistoryTestHost.WaitUntilAsync(() => row.VisiblePills.Count == 1);

        Assert.Equal("v1", row.VisiblePills[0].Text);
        Assert.Single(host.Logs.Queries);
    }

    [Fact]
    public async Task A_refs_refresh_with_a_tip_the_store_does_not_know_reloads_the_log()
    {
        using HistoryTestHost host = Host(40);
        host.Refs.Refs = new RepoRefs([], [], [], new RepoHeadInfo("main", HistoryTestGraph.IdOf("c0")), null);
        await host.Model.ActivateAsync(null, CancellationToken.None);

        host.Refs.Refs = new RepoRefs([], [], [], new RepoHeadInfo("main", HistoryTestGraph.IdOf("c2")), null);
        host.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await HistoryTestHost.WaitUntilAsync(() => host.Logs.Queries.Count == 2);

        Assert.Equal(2, host.Logs.Queries.Count);
    }

    [Fact]
    public async Task Opening_the_details_in_a_window_asks_the_window_service_for_a_commit_window()
    {
        using HistoryTestHost host = Host(30);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Model.SelectRow(RowAt(host.Model, 4));
        await HistoryTestHost.WaitUntilAsync(() => host.Details.Title == "c4");

        host.Details.OpenInWindowCommand.Execute(null);

        (string method, object?[] arguments) = Assert.Single(host.WindowCalls.Calls);
        Assert.Equal("OpenOrActivate", method);
        Assert.Equal(cGitDiff.Windowing.WindowingKeys.Commit(host.Repo, HistoryTestGraph.IdOf("c4").ToString()), arguments[0]);
    }

    private const int CommitBatchSize = 500;
}
