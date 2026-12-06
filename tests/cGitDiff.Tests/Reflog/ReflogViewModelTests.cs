using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.AppModes;
using cGitDiff.Core.Merge;
using cGitDiff.Reflog;
using cGitDiff.Tests.Pickers;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.Reflog;

public sealed class ReflogViewModelTests : IDisposable
{
    private readonly ReflogTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public async Task The_window_lists_the_reflog_of_head_in_time_order_with_the_branches_to_pick_from()
    {
        host.Repo.CommitFile("a.txt", "a\n", "first");
        host.Repo.Branch("topic");
        host.Repo.CommitFile("a.txt", "b\n", "second");
        var model = host.CreateViewModel();

        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;

        Assert.Equal(["HEAD", "main", "topic"], model.Refs);
        Assert.Equal(["commit: second", "commit (initial): first"], model.Rows.Select(row => row.Message));
        ReflogRowViewModel newest = model.Rows[0];
        Assert.Equal("commit", newest.ActionText);
        Assert.Equal("second", newest.DetailText);
        Assert.Contains("→", newest.MoveText);
        Assert.StartsWith("start →", model.Rows[1].MoveText);
        Assert.Contains("Reflog", model.Title);
        Assert.False(model.HasMore);
    }

    [Fact]
    public async Task Picking_a_branch_shows_the_reflog_of_that_branch()
    {
        host.Repo.CommitFile("a.txt", "a\n", "first");
        host.Repo.CheckoutNew("topic");
        host.Repo.CommitFile("a.txt", "b\n", "on topic");
        host.Repo.Checkout("main");
        var model = host.CreateViewModel();
        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;

        model.SelectedRef = "topic";
        await model.PendingLoad;

        Assert.Equal(["commit: on topic", "branch: Created from HEAD"], model.Rows.Select(row => row.Message));
    }

    [Fact]
    public async Task A_long_reflog_pages_in_as_the_list_is_scrolled()
    {
        for (int i = 0; i < 5; i++)
        {
            host.Repo.CommitFile("a.txt", $"{i}\n", $"commit {i}");
        }

        var model = host.CreateViewModel();
        model.PageSize = 2;
        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;
        Assert.Equal(2, model.Rows.Count);
        Assert.True(model.HasMore);

        await model.LoadMoreCommand.ExecuteAsync(null);
        await model.LoadMoreCommand.ExecuteAsync(null);

        Assert.Equal(5, model.Rows.Count);
        Assert.False(model.HasMore);
        Assert.Equal("commit: commit 4", model.Rows[0].Message);
        Assert.Equal("commit (initial): commit 0", model.Rows[4].Message);
    }

    [Fact]
    public async Task The_row_menu_offers_checkout_a_new_branch_and_the_three_resets()
    {
        host.Repo.CommitFile("a.txt", "a\n", "first");
        var model = host.CreateViewModel();
        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;

        var items = model.BuildRowMenu(model.Rows[0]);

        Assert.Equal(["Check out (detached)", "Create branch here…", "Reset current branch to here"], items.Select(item => item.Header));
        Assert.Equal(["Soft — keep changes staged", "Mixed — keep changes unstaged", "Hard — discard changes…"], items[2].Children.Select(item => item.Header));
        Assert.True(items[2].Children[2].IsDanger);
    }

    [Fact]
    public async Task Checking_out_a_row_detaches_head_at_its_commit()
    {
        var first = host.Repo.CommitFile("a.txt", "a\n", "first");
        host.Repo.CommitFile("a.txt", "b\n", "second");
        var model = host.CreateViewModel();
        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;

        await model.CheckoutCommand.ExecuteAsync(model.Rows[1]);

        Assert.Equal(first, host.Repo.Head);
        Assert.Equal(string.Empty, host.Repo.Git("branch", "--show-current"));
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Success);
    }

    [Fact]
    public async Task Creating_a_branch_from_a_row_makes_it_at_that_commit_without_switching()
    {
        var first = host.Repo.CommitFile("a.txt", "a\n", "first");
        host.Repo.CommitFile("a.txt", "b\n", "second");
        host.Dialogs.UseInitialText = true;
        var model = host.CreateViewModel();
        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;

        await model.CreateBranchCommand.ExecuteAsync(model.Rows[1]);

        string branch = $"restored-{first.ToShortString(7)}";
        Assert.Equal(first.ToString(), host.Repo.Git("rev-parse", branch));
        Assert.Equal("main", host.Repo.Git("branch", "--show-current"));
    }

    [Fact]
    public async Task A_branch_name_that_exists_is_refused_by_the_prompt_validation()
    {
        host.Repo.CommitFile("a.txt", "a\n", "first");
        host.Dialogs.PromptAnswer = null;
        var model = host.CreateViewModel();
        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;

        await model.CreateBranchCommand.ExecuteAsync(model.Rows[0]);

        var prompt = Assert.Single(host.Dialogs.Prompts);
        Assert.NotNull(prompt.Validate("main"));
        Assert.Null(prompt.Validate("fresh-name"));
    }

    [Theory]
    [InlineData(MergeResetMode.Soft, "M  a.txt")]
    [InlineData(MergeResetMode.Mixed, " M a.txt")]
    public async Task A_soft_or_mixed_reset_to_a_row_moves_the_branch_and_keeps_the_changes(MergeResetMode mode, string status)
    {
        var first = host.Repo.CommitFile("a.txt", "a\n", "first");
        host.Repo.CommitFile("a.txt", "b\n", "second");
        var model = host.CreateViewModel();
        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;

        await model.ResetCommand.ExecuteAsync(new ReflogResetRequest(model.Rows[1], mode));

        Assert.Equal(first, host.Repo.Head);
        Assert.Equal(status, host.Repo.Git("status", "--porcelain"));
        Assert.Empty(host.Dialogs.Dangers);
    }

    [Fact]
    public async Task A_hard_reset_asks_with_the_danger_dialog_and_does_nothing_when_declined()
    {
        host.Repo.CommitFile("a.txt", "a\n", "first");
        var second = host.Repo.CommitFile("a.txt", "b\n", "second");
        host.Dialogs.DangerResult = false;
        var model = host.CreateViewModel();
        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;

        await model.ResetCommand.ExecuteAsync(new ReflogResetRequest(model.Rows[1], MergeResetMode.Hard));

        Assert.Equal(second, host.Repo.Head);
        Assert.Contains("discarded", Assert.Single(host.Dialogs.Dangers).Consequence);
    }

    [Fact]
    public async Task A_hard_reset_that_is_confirmed_moves_the_branch_and_the_files()
    {
        var first = host.Repo.CommitFile("a.txt", "a\n", "first");
        host.Repo.CommitFile("a.txt", "b\n", "second");
        var model = host.CreateViewModel();
        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;

        await model.ResetCommand.ExecuteAsync(new ReflogResetRequest(model.Rows[1], MergeResetMode.Hard));

        Assert.Equal(first, host.Repo.Head);
        Assert.Equal("a\n", File.ReadAllText(Path.Combine(host.Repo.Path, "a.txt")));
        await PickerWait.UntilAsync(() => host.Toasts.Toasts.Count > 0);
    }

    [Fact]
    public void The_window_key_is_the_same_for_the_same_worktree_whatever_the_casing()
    {
        var lower = cGitDiff.Tests.App.FakeWorkspace.MakeRepo("repo-one");
        var upper = lower with { WorktreeRoot = lower.WorktreeRoot.ToUpperInvariant() };

        Assert.Equal(ReflogWindow.KeyFor(lower), ReflogWindow.KeyFor(upper));
        Assert.StartsWith("Reflog:", ReflogWindow.KeyFor(lower));
    }

    [Fact]
    public async Task A_window_opened_before_a_bisect_follows_the_gate_live_and_comes_back_after_it()
    {
        host.Repo.CommitFile("a.txt", "a\n", "first");
        host.Repo.CommitFile("a.txt", "b\n", "second");
        var model = host.CreateViewModel();
        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;
        ReflogRowViewModel row = model.Rows[1];
        int changes = 0;
        model.CheckoutCommand.CanExecuteChanged += (_, _) => changes++;
        Assert.All(AllItems(model.BuildRowMenu(row)), item => Assert.True(item.IsEnabled));
        Assert.True(model.CheckoutCommand.CanExecute(row));

        host.Gate.SetMode(AppMode.Bisect);

        Assert.All(AllItems(model.BuildRowMenu(row)), item => Assert.False(item.IsEnabled));
        Assert.All(AllItems(model.BuildRowMenu(row)), item => Assert.Equal(host.Gate.DisabledReason, item.DisabledReason));
        Assert.Equal(AppModeGate.BisectDisabledReason, model.BuildRowMenu(row)[0].DisabledReason);
        Assert.False(model.CheckoutCommand.CanExecute(row));
        Assert.False(model.CreateBranchCommand.CanExecute(row));
        Assert.False(model.ResetCommand.CanExecute(new ReflogResetRequest(row, MergeResetMode.Hard)));
        Assert.Equal(1, changes);
        GitObjectId head = host.Repo.Head;
        await model.CheckoutCommand.ExecuteAsync(row);
        await model.CreateBranchCommand.ExecuteAsync(row);
        await model.ResetCommand.ExecuteAsync(new ReflogResetRequest(row, MergeResetMode.Hard));
        Assert.Equal(head, host.Repo.Head);
        Assert.Empty(host.Dialogs.Prompts);
        Assert.Empty(host.Dialogs.Dangers);
        Assert.Equal(row.Message, model.Rows[1].Message);

        int beforeReturning = changes;
        host.Gate.SetMode(AppMode.Normal);

        Assert.All(AllItems(model.BuildRowMenu(row)), item => Assert.True(item.IsEnabled));
        Assert.All(AllItems(model.BuildRowMenu(row)), item => Assert.Null(item.DisabledReason));
        Assert.True(model.CheckoutCommand.CanExecute(row));
        Assert.True(changes > beforeReturning);
    }

    [Fact]
    public async Task The_window_follows_the_bisect_of_its_worktree_through_the_mode_registry()
    {
        host.Repo.CommitFile("a.txt", "a\n", "first");
        RepoContext repo = await host.OpenAsync();
        var registry = new AppModeWorktreeRegistry();
        using var follower = new AppModeWorktreeFollower(registry, host.Gate);
        follower.Follow(repo);
        var model = host.CreateViewModel();
        await model.ShowAsync(repo);
        await model.PendingLoad;

        registry.Publish(repo, AppMode.Bisect);
        Assert.All(AllItems(model.BuildRowMenu(model.Rows[0])), item => Assert.False(item.IsEnabled));

        registry.Publish(repo, AppMode.Normal);
        Assert.All(AllItems(model.BuildRowMenu(model.Rows[0])), item => Assert.True(item.IsEnabled));
    }

    private static IEnumerable<MenuItemModel> AllItems(IEnumerable<MenuItemModel> items)
    {
        foreach (MenuItemModel item in items)
        {
            yield return item;

            foreach (MenuItemModel child in AllItems(item.Children))
            {
                yield return child;
            }
        }
    }
}
