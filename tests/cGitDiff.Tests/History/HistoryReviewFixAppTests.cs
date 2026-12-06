using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Menus;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.History;

/// <summary>Regression tests for the code review findings of the History pages, windows and commit actions.</summary>
public sealed class HistoryReviewFixAppTests
{
    private static RepoRefs RefsOnBranch(string branch)
    {
        GitObjectId head = HistoryTestGraph.IdOf("c0");
        var branches = new List<LocalBranchInfo> { new(branch, head, true, null, 0, 0, false, null, DateTimeOffset.UnixEpoch) };
        return new RepoRefs(branches, [], [], new RepoHeadInfo(branch, head), null);
    }

    private static MenuItemModel ItemNamed(IEnumerable<MenuItemModel> items, string header) => items.Single(item => item.Header == header);

    private static Task Invoke(MenuItemModel item) => ((IAsyncRelayCommand)item.Command!).ExecuteAsync(null);

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(InvalidDataException))]
    [InlineData(typeof(FormatException))]
    public async Task A_load_that_fails_on_a_file_or_a_record_shows_the_error_and_ends_cleanly(Type failure)
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(10));
        host.Logs.StreamFailure = (Exception)Activator.CreateInstance(failure, "the record is broken")!;

        await host.Model.ActivateAsync(null, CancellationToken.None);
        Exception? faulted = await Record.ExceptionAsync(() => host.Model.LoadTask);

        Assert.Null(faulted);
        Assert.Equal("the record is broken", host.Model.LoadError);
        Assert.False(host.Model.IsLoading);
    }

    [Fact]
    public async Task A_pane_that_loads_its_own_repository_info_reads_it_again_for_every_commit()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(20));
        host.Refs.Refs = RefsOnBranch("feature");
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c3"));
        Assert.Contains("Reset feature to here", host.Details.BuildMoreMenu().Select(item => item.Header));

        host.Refs.Refs = RefsOnBranch("topic");
        await host.Details.ShowCommitAsync(host.Repo, HistoryTestGraph.IdOf("c3"));

        Assert.Contains("Reset topic to here", host.Details.BuildMoreMenu().Select(item => item.Header));
    }

    [Fact]
    public async Task A_reset_asks_about_the_branch_that_is_checked_out_now_not_the_one_the_menu_was_built_for()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(20));
        host.Refs.Refs = RefsOnBranch("feature");
        await host.Model.ActivateAsync(null, CancellationToken.None);
        MenuItemModel reset = ItemNamed(host.Model.BuildCommitMenu((HistoryRowViewModel)host.Model.Rows[3]!), "Reset feature to here");

        host.Refs.Refs = RefsOnBranch("main");
        await Invoke(reset.Children[2]);

        Assert.Contains(host.Dialogs.Confirms, request => request.Title == "Protected branch" && request.Message.Contains("main", StringComparison.Ordinal));
        Assert.Contains("main", host.Dialogs.Dangers.Single().Title, StringComparison.Ordinal);
        (string method, object?[] arguments) = host.MergeCalls.Calls.Single();
        Assert.Equal("ResetAsync", method);
        Assert.Equal(MergeResetMode.Hard, arguments[2]);
    }

    [Fact]
    public async Task A_cherry_pick_and_a_rebase_also_ask_about_the_branch_that_is_checked_out_now()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(20));
        host.Refs.Refs = RefsOnBranch("feature");
        await host.Model.ActivateAsync(null, CancellationToken.None);
        IReadOnlyList<MenuItemModel> menu = host.Model.BuildCommitMenu((HistoryRowViewModel)host.Model.Rows[3]!);

        host.Refs.Refs = RefsOnBranch("main");
        await Invoke(ItemNamed(menu, "Cherry-pick onto feature"));
        await Invoke(ItemNamed(menu, "Rebase feature onto here"));

        Assert.Equal(2, host.Dialogs.Confirms.Count(request => request.Title == "Protected branch"));
    }

    [Fact]
    public async Task The_same_commit_opened_from_two_worktrees_gets_two_window_keys()
    {
        using var first = new HistoryTestHost(HistoryTestGraph.Linear(10));
        using var second = new HistoryTestHost(HistoryTestGraph.Linear(10));
        second.Workspace.Focus(FakeWorkspace.MakeRepo("another-worktree"));
        GitObjectId id = HistoryTestGraph.IdOf("c2");

        await first.Details.ShowCommitAsync(first.Repo, id);
        await second.Details.ShowCommitAsync(second.Repo, id);
        first.Details.OpenInWindowCommand.Execute(null);
        second.Details.OpenInWindowCommand.Execute(null);

        string firstKey = (string)first.WindowCalls.Calls.Single().Arguments[0]!;
        string secondKey = (string)second.WindowCalls.Calls.Single().Arguments[0]!;
        Assert.NotEqual(firstKey, secondKey);
        Assert.Contains(id.ToString(), firstKey, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_comparison_window_is_keyed_by_worktree_too()
    {
        using var first = new HistoryTestHost(HistoryTestGraph.Linear(10));
        using var second = new HistoryTestHost(HistoryTestGraph.Linear(10));
        second.Workspace.Focus(FakeWorkspace.MakeRepo("another-worktree"));

        await first.Details.ShowComparisonAsync(first.Repo, HistoryTestGraph.IdOf("c5"), HistoryTestGraph.IdOf("c1"));
        await second.Details.ShowComparisonAsync(second.Repo, HistoryTestGraph.IdOf("c5"), HistoryTestGraph.IdOf("c1"));
        first.Details.OpenInWindowCommand.Execute(null);
        second.Details.OpenInWindowCommand.Execute(null);

        Assert.NotEqual(first.WindowCalls.Calls.Single().Arguments[0], second.WindowCalls.Calls.Single().Arguments[0]);
    }
}
