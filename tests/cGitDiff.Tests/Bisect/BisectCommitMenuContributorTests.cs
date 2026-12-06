using cGitDiff.Bisect;
using cGitDiff.Core.Bisect;
using cGitDiff.Menus;
using cGitDiff.Tests.Shell;
using cGitDiff.Windowing;
using static cGitDiff.Tests.Bisect.BisectTestStates;

namespace cGitDiff.Tests.Bisect;

public sealed class BisectCommitMenuContributorTests : IDisposable
{
    private readonly BisectControllerHost host = new();
    private readonly BisectCommitMenuContributor contributor;

    public BisectCommitMenuContributorTests()
    {
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));
        contributor = new BisectCommitMenuContributor(host.Session, host.Controller, host.Monitor, new WindowingPageAccess());
    }

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public void Two_selected_commits_offer_a_bisect_between_them()
    {
        MenuItemModel item = Assert.Single(Items(Bad, Good));

        Assert.Equal("Bisect between these 2 commits…", item.Header);
        Assert.True(item.IsEnabled);
        Assert.Equal(BisectCommitMenuContributor.EntryGroup, item.Group);
    }

    [Fact]
    public void Running_the_between_entry_asks_to_bisect_the_pair_in_the_order_selected()
    {
        host.Service.Plan = BisectControllerHost.SamplePlan();
        host.Service.Next = Testing();
        MenuItemModel item = Assert.Single(Items(Bad, Good));

        item.Command!.Execute(null);

        Assert.Equal($"plan-between {Bad} {Good}", host.Service.Calls[0]);
        Assert.Single(host.Dialogs.Customs);
    }

    [Fact]
    public void One_commit_that_is_not_head_offers_a_bisect_from_it_to_the_branch()
    {
        MenuItemModel item = Assert.Single(Items(Good));

        Assert.Equal("Bisect from here to main…", item.Header);
    }

    [Fact]
    public void Running_the_from_entry_takes_the_commit_as_good_and_head_as_bad()
    {
        host.Service.Plan = BisectControllerHost.SamplePlan();
        host.Service.Next = Testing();
        MenuItemModel item = Assert.Single(Items(Good));

        item.Command!.Execute(null);

        Assert.Equal($"plan {Good} {Bad}", host.Service.Calls[0]);
        Assert.Equal($"start {Good} {Bad}", host.Service.Calls[1]);
    }

    [Fact]
    public void On_a_detached_head_the_entry_says_head_instead_of_a_branch()
    {
        host.Monitor.Set(ShellSnapshots.Detached());

        MenuItemModel item = Assert.Single(Items(Good));

        Assert.Equal("Bisect from here to HEAD…", item.Header);
    }

    [Fact]
    public void A_commit_the_host_knows_is_not_an_ancestor_of_head_gets_no_from_here_entry()
    {
        var context = new MenuCommitContext(host.Repo, [Good], Bad) { IsAncestorOfHead = commit => commit != Good };

        Assert.Empty(contributor.GetItems(context));
    }

    [Fact]
    public void A_commit_the_host_confirms_as_an_ancestor_of_head_gets_the_entry()
    {
        var context = new MenuCommitContext(host.Repo, [Good], Bad) { IsAncestorOfHead = commit => commit == Good };

        Assert.Single(contributor.GetItems(context));
    }

    [Fact]
    public void The_head_commit_itself_has_nothing_to_bisect_from()
    {
        Assert.Empty(Items(Bad));
    }

    [Fact]
    public void Without_a_head_or_with_more_than_two_commits_there_is_no_entry()
    {
        Assert.Empty(contributor.GetItems(new MenuCommitContext(host.Repo, [Good], null)));
        Assert.Empty(Items(Good, Middle, Test));
        Assert.Empty(contributor.GetItems(new MenuCommitContext(host.Repo, [], Bad)));
    }

    [Fact]
    public void While_bisecting_a_commit_in_range_can_be_marked_good_bad_or_skipped_and_the_bisect_ended()
    {
        host.Session.Apply(Testing());

        IReadOnlyList<MenuItemModel> items = Items(Middle);

        Assert.Equal(["Mark good", "Mark bad", "Skip", "End bisect"], items.Select(item => item.Header));
        Assert.All(items, item => Assert.True(item.IsEnabled));
    }

    [Fact]
    public async Task A_mark_from_the_menu_marks_that_commit()
    {
        host.Service.Plan = BisectControllerHost.SamplePlan();
        await host.StartedAsync(Testing());
        host.Service.Next = Testing();

        Items(Middle)[0].Command!.Execute(null);
        Items(Middle)[1].Command!.Execute(null);
        Items(Middle)[2].Command!.Execute(null);

        Assert.Equal([$"mark Good {Middle}", $"mark Bad {Middle}", $"mark Skip {Middle}"], host.Service.Calls);
    }

    [Fact]
    public async Task A_mark_on_the_commit_under_test_marks_the_checked_out_commit()
    {
        await host.StartedAsync(Testing());
        host.Service.Next = Testing();

        Items(Test)[0].Command!.Execute(null);

        Assert.Equal(["mark Good -"], host.Service.Calls);
    }

    [Theory]
    [InlineData(5, "Only commits between the last good one and the bad one can be marked")]
    [InlineData(1, "Only commits between the last good one and the bad one can be marked")]
    [InlineData(9, "Only commits between the last good one and the bad one can be marked")]
    public void A_commit_outside_the_range_or_the_bad_one_cannot_be_marked_and_the_tooltip_says_why(int commit, string reason)
    {
        host.Session.Apply(Testing());

        IReadOnlyList<MenuItemModel> items = Items(Id(commit));

        Assert.All(items.Take(3), item =>
        {
            Assert.False(item.IsEnabled);
            Assert.Equal(reason, item.DisabledReason);
        });
        Assert.True(items[3].IsEnabled);
    }

    [Fact]
    public void Several_selected_commits_cannot_be_marked_at_once()
    {
        host.Session.Apply(Testing());

        IReadOnlyList<MenuItemModel> items = Items(Middle, Test);

        Assert.All(items.Take(3), item => Assert.Equal("Select one commit to mark it", item.DisabledReason));
    }

    [Fact]
    public void After_the_first_bad_commit_is_found_only_ending_is_offered()
    {
        host.Session.Apply(Found());

        MenuItemModel item = Assert.Single(Items(Middle));

        Assert.Equal("End bisect", item.Header);
        Assert.Same(host.Controller.EndCommand, item.Command);
    }

    [Fact]
    public void While_bisecting_the_entries_to_start_another_bisect_are_gone()
    {
        host.Session.Apply(Testing());

        Assert.DoesNotContain(Items(Good, Bad), item => item.Group == BisectCommitMenuContributor.EntryGroup);
        Assert.DoesNotContain(Items(Good), item => item.Header.StartsWith("Bisect from", StringComparison.Ordinal));
    }

    [Fact]
    public void The_items_sit_above_historys_own_groups_and_end_below_them()
    {
        host.Session.Apply(Testing());

        IReadOnlyList<MenuItemModel> items = Items(Middle);

        Assert.All(items.Take(3), item => Assert.True(item.Order < 0));
        Assert.True(items[3].Order >= 100);
    }

    private IReadOnlyList<MenuItemModel> Items(params GitObjectId[] selected)
    {
        return contributor.GetItems(new MenuCommitContext(host.Repo, selected, Bad));
    }
}
