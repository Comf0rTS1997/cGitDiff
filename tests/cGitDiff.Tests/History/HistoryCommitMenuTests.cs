using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.History;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Menus;

namespace cGitDiff.Tests.History;

public sealed class HistoryCommitMenuTests
{
    private static readonly HistoryRemoteLink GitHub = new(HistoryRemoteHost.GitHub, "https://github.com/acme/tool");

    private static async Task<HistoryTestHost> ActivatedAsync(IReadOnlyList<HistoryCommitHeader> commits, bool detached)
    {
        var host = new HistoryTestHost(commits);
        GitObjectId head = HistoryTestGraph.IdOf("c0");
        LocalBranchInfo[] branches =
        [
            new("main", head, !detached, null, 0, 0, false, null, DateTimeOffset.UnixEpoch),
            new("topic", HistoryTestGraph.IdOf("c5"), false, null, 0, 0, false, null, DateTimeOffset.UnixEpoch),
        ];

        host.Refs.Refs = new RepoRefs(branches, [], [], new RepoHeadInfo(detached ? null : "main", head), null);
        host.Remote.Link = GitHub;
        await host.Model.ActivateAsync(null, CancellationToken.None);
        return host;
    }

    private static HistoryRowViewModel RowAt(HistoryTestHost host, int row) => (HistoryRowViewModel)host.Model.Rows[row]!;

    private static string[] Headers(IEnumerable<MenuItemModel> items) => items.Where(item => !item.IsSeparator).Select(item => item.Header).ToArray();

    private static MenuItemModel ItemNamed(IEnumerable<MenuItemModel> items, string header) => items.Single(item => item.Header == header);

    private static Task Invoke(MenuItemModel item) => ((IAsyncRelayCommand)item.Command!).ExecuteAsync(null);

    [Fact]
    public async Task A_commit_menu_lists_the_commit_actions_in_groups()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);

        IReadOnlyList<MenuItemModel> items = host.Model.BuildCommitMenu(RowAt(host, 3));

        Assert.Equal(
            ["Checkout", "Create tag here…", "Cherry-pick onto main", "Revert commit", "Reset main to here", "Rebase main onto here", "Copy SHA", "Copy message", "Open on remote"],
            Headers(items));
        Assert.Equal(3, items.Count(item => item.IsSeparator));
        Assert.Equal(["Soft — keep changes staged", "Mixed — keep changes unstaged", "Hard — discard changes…"], ItemNamed(items, "Reset main to here").Children.Select(child => child.Header).ToArray());
        Assert.True(ItemNamed(items, "Reset main to here").Children[2].IsDanger);
    }

    [Fact]
    public async Task The_checked_out_commit_cannot_be_cherry_picked_or_rebased_onto()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);

        IReadOnlyList<MenuItemModel> items = host.Model.BuildCommitMenu(RowAt(host, 0));

        Assert.False(ItemNamed(items, "Cherry-pick onto main").IsEnabled);
        Assert.False(ItemNamed(items, "Rebase main onto here").IsEnabled);
        Assert.NotNull(ItemNamed(items, "Cherry-pick onto main").DisabledReason);
    }

    [Fact]
    public async Task A_merge_commit_cannot_be_reverted()
    {
        HistoryTestGraph graph = new HistoryTestGraph().Add("c0", "c1", "c2").Add("c1").Add("c2");
        using HistoryTestHost host = await ActivatedAsync(graph.Commits, detached: false);

        IReadOnlyList<MenuItemModel> items = host.Model.BuildCommitMenu(RowAt(host, 0));

        Assert.False(ItemNamed(items, "Revert commit").IsEnabled);
        Assert.True(ItemNamed(host.Model.BuildCommitMenu(RowAt(host, 1)), "Revert commit").IsEnabled);
    }

    [Fact]
    public async Task A_detached_head_labels_the_reset_with_head_and_cannot_rebase()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: true);

        IReadOnlyList<MenuItemModel> items = host.Model.BuildCommitMenu(RowAt(host, 4));

        Assert.Equal("Reset HEAD to here", ItemNamed(items, "Reset HEAD to here").Header);
        Assert.False(ItemNamed(items, "Rebase HEAD onto here").IsEnabled);
    }

    [Fact]
    public async Task Open_on_remote_is_left_out_when_the_host_is_unknown()
    {
        using HistoryTestHost host = new(HistoryTestGraph.Linear(10));
        await host.Model.ActivateAsync(null, CancellationToken.None);

        Assert.DoesNotContain("Open on remote", Headers(host.Model.BuildCommitMenu(RowAt(host, 2))));
    }

    [Fact]
    public async Task In_bisect_mode_the_commit_actions_are_disabled_with_the_reason_and_the_copy_items_and_contributions_stay_enabled()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);
        host.CommitContributor.Items.Add(new MenuItemModel { Header = "Mark good", Group = "bisect", Order = 120 });
        host.Gate.SetMode(AppMode.Bisect);

        IReadOnlyList<MenuItemModel> items = host.Model.BuildCommitMenu(RowAt(host, 3)).Where(item => !item.IsSeparator).ToList();

        string[] stayEnabled = ["Copy SHA", "Copy message", "Open on remote", "Mark good"];
        Assert.All(items.Where(item => stayEnabled.Contains(item.Header)), item => Assert.True(item.IsEnabled));
        MenuItemModel[] changing = [.. items.Where(item => !stayEnabled.Contains(item.Header))];
        Assert.Contains(changing, item => item.Header == "Checkout");
        Assert.All(changing, item =>
        {
            Assert.False(item.IsEnabled);
            Assert.Equal(AppModeGate.BisectDisabledReason, item.DisabledReason);
        });
    }

    [Fact]
    public async Task Contributed_items_join_the_menu_and_see_the_selection_in_order()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);
        host.CommitContributor.Items.Add(new MenuItemModel { Header = "Create branch here…", Group = HistoryCommitMenu.CommitGroup, Order = 100 });

        IReadOnlyList<MenuItemModel> single = host.Model.BuildCommitMenu(RowAt(host, 6));
        host.Model.SelectRow(RowAt(host, 2));
        host.Model.CompareWithRow(RowAt(host, 9));
        host.Model.BuildCommitMenu(RowAt(host, 9));
        host.Model.BuildCommitMenu(RowAt(host, 12));

        Assert.Equal(["Checkout", "Create tag here…", "Create branch here…"], Headers(single).Take(3).ToArray());
        Assert.Equal([HistoryTestGraph.IdOf("c6")], host.CommitContributor.Contexts[0].SelectedCommits);
        Assert.Equal([HistoryTestGraph.IdOf("c2"), HistoryTestGraph.IdOf("c9")], host.CommitContributor.Contexts[1].SelectedCommits);
        Assert.Equal([HistoryTestGraph.IdOf("c12")], host.CommitContributor.Contexts[2].SelectedCommits);
        Assert.Equal(HistoryTestGraph.IdOf("c0"), host.CommitContributor.Contexts[0].Head);
    }

    [Fact]
    public async Task Checkout_of_a_commit_no_branch_points_at_asks_before_detaching()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);

        await Invoke(ItemNamed(host.Model.BuildCommitMenu(RowAt(host, 3)), "Checkout"));

        Assert.Equal("Check out in detached HEAD?", host.Dialogs.Confirms.Single().Title);
        (string method, object?[] arguments) = host.BranchCalls.Calls.Single();
        Assert.Equal("CheckoutDetachedAsync", method);
        Assert.Equal(HistoryTestGraph.IdOf("c3").ToString(), arguments[1]);
    }

    [Fact]
    public async Task Checkout_of_a_commit_a_branch_points_at_switches_to_that_branch()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);

        await Invoke(ItemNamed(host.Model.BuildCommitMenu(RowAt(host, 5)), "Checkout"));

        (string method, object?[] arguments) = host.BranchCalls.Calls.Single();
        Assert.Equal("CheckoutAsync", method);
        Assert.Equal("topic", arguments[1]);
        Assert.Empty(host.Dialogs.Confirms);
    }

    [Fact]
    public async Task Declining_the_detach_question_changes_nothing()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);
        host.Dialogs.ConfirmResult = false;

        await Invoke(ItemNamed(host.Model.BuildCommitMenu(RowAt(host, 3)), "Checkout"));

        Assert.Empty(host.BranchCalls.Calls);
    }

    [Fact]
    public async Task Cherry_pick_onto_a_protected_branch_asks_first()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);

        await Invoke(ItemNamed(host.Model.BuildCommitMenu(RowAt(host, 3)), "Cherry-pick onto main"));

        Assert.Equal("Protected branch", host.Dialogs.Confirms.Single().Title);
        Assert.Equal("CherryPickAsync", host.MergeCalls.Calls.Single().Method);

        host.Dialogs.ConfirmResult = false;
        host.MergeCalls.Calls.Clear();
        await Invoke(ItemNamed(host.Model.BuildCommitMenu(RowAt(host, 4)), "Cherry-pick onto main"));

        Assert.Empty(host.MergeCalls.Calls);
    }

    [Fact]
    public async Task Revert_asks_for_confirmation_and_then_runs()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);

        await Invoke(ItemNamed(host.Model.BuildCommitMenu(RowAt(host, 3)), "Revert commit"));

        Assert.Contains(host.Dialogs.Confirms, request => request.Title == "Revert this commit?");
        Assert.Equal("RevertAsync", host.MergeCalls.Calls.Single().Method);
    }

    [Fact]
    public async Task A_hard_reset_always_asks_with_the_danger_dialog_and_a_soft_one_does_not()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);
        MenuItemModel reset = ItemNamed(host.Model.BuildCommitMenu(RowAt(host, 3)), "Reset main to here");

        host.Dialogs.DangerResult = false;
        await Invoke(reset.Children[2]);
        Assert.Single(host.Dialogs.Dangers);
        Assert.Empty(host.MergeCalls.Calls);

        host.Dialogs.DangerResult = true;
        await Invoke(reset.Children[2]);
        (string method, object?[] arguments) = host.MergeCalls.Calls.Single();
        Assert.Equal("ResetAsync", method);
        Assert.Equal(MergeResetMode.Hard, arguments[2]);

        host.Dialogs.Dangers.Clear();
        host.MergeCalls.Calls.Clear();
        await Invoke(reset.Children[0]);
        Assert.Empty(host.Dialogs.Dangers);
        Assert.Equal(MergeResetMode.Soft, host.MergeCalls.Calls.Single().Arguments[2]);
    }

    [Fact]
    public async Task Rebase_onto_a_commit_runs_the_rebase_with_the_commit_id()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);

        await Invoke(ItemNamed(host.Model.BuildCommitMenu(RowAt(host, 3)), "Rebase main onto here"));

        (string method, object?[] arguments) = host.MergeCalls.Calls.Single();
        Assert.Equal("RebaseAsync", method);
        Assert.Equal(HistoryTestGraph.IdOf("c3").ToString(), arguments[1]);
    }

    [Theory]
    [InlineData(false, "CreateLightweightAsync")]
    [InlineData(true, "CreateAnnotatedAsync")]
    public async Task Create_tag_makes_a_lightweight_or_annotated_tag_at_the_commit(bool annotated, string expectedCall)
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);
        host.Dialogs.FillCustom = content =>
        {
            var dialog = (HistoryTagDialogViewModel)content;
            dialog.Name = "v9";
            dialog.IsAnnotated = annotated;
            dialog.Message = "release nine";
        };

        await Invoke(ItemNamed(host.Model.BuildCommitMenu(RowAt(host, 3)), "Create tag here…"));

        (string method, object?[] arguments) = host.TagCalls.Calls.Single();
        Assert.Equal(expectedCall, method);
        Assert.Equal("v9", arguments[1]);
        Assert.Equal(HistoryTestGraph.IdOf("c3").ToString(), arguments[2]);
    }

    [Fact]
    public async Task Copy_and_open_on_remote_use_the_clipboard_and_the_launcher()
    {
        using HistoryTestHost host = await ActivatedAsync(HistoryTestGraph.Linear(30), detached: false);
        IReadOnlyList<MenuItemModel> items = host.Model.BuildCommitMenu(RowAt(host, 3));
        GitObjectId id = HistoryTestGraph.IdOf("c3");

        await Invoke(ItemNamed(items, "Copy SHA"));
        await Invoke(ItemNamed(items, "Copy message"));
        await Invoke(ItemNamed(items, "Open on remote"));

        Assert.Equal([id.ToString(), "c3"], host.Clipboard.Copied.ToArray());
        Assert.Equal(GitHub.CommitUri(id), host.Launcher.Opened.Single());
    }

    [Fact]
    public async Task The_tag_dialog_accepts_only_valid_new_names()
    {
        var dialog = new HistoryTagDialogViewModel("c3", new HashSet<string> { "v1" });

        dialog.Name = "v1";
        Assert.False(dialog.CanConfirm);
        dialog.Name = "bad name";
        Assert.False(dialog.CanConfirm);
        dialog.Name = "v2..x";
        Assert.False(dialog.CanConfirm);
        dialog.Name = "v2";
        Assert.True(dialog.CanConfirm);
        dialog.IsAnnotated = true;
        Assert.False(dialog.CanConfirm);
        dialog.Message = "notes";
        Assert.True(dialog.CanConfirm);
        await Task.CompletedTask;
    }
}
