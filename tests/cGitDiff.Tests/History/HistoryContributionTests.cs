using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Safety;

namespace cGitDiff.Tests.History;

public sealed class HistoryContributionTests
{
    private static HistoryTagMenuContributor TagContributor(HistoryTestHost host)
    {
        return new HistoryTagMenuContributor(host.Tags, host.Refs, host.Runner, host.Dialogs, host.Toasts, host.Safety, host.Gate);
    }

    private static MenuRefContext Context(HistoryTestHost host, MenuRefKind kind, string name)
    {
        return new MenuRefContext(host.Repo, kind, name, HistoryTestGraph.IdOf("c1"));
    }

    private static RemoteBranchInfo Remote(string remote)
    {
        return new RemoteBranchInfo($"{remote}/main", remote, HistoryTestGraph.IdOf("c1"), DateTimeOffset.UnixEpoch);
    }

    private static Task Run(MenuItemModel item) => ((IAsyncRelayCommand)item.Command!).ExecuteAsync(null);

    [Fact]
    public void Only_tags_get_the_push_and_delete_items_and_they_are_disabled_in_bisect_mode()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        HistoryTagMenuContributor contributor = TagContributor(host);

        Assert.Equal(["Push tag", "Delete tag…", "Delete tag on remote…"], contributor.GetItems(Context(host, MenuRefKind.Tag, "v1")).Select(item => item.Header).ToArray());
        Assert.True(contributor.GetItems(Context(host, MenuRefKind.Tag, "v1"))[1].IsDanger);
        Assert.All(contributor.GetItems(Context(host, MenuRefKind.Tag, "v1")), item => Assert.True(item.IsEnabled));
        Assert.Empty(contributor.GetItems(Context(host, MenuRefKind.LocalBranch, "main")));

        host.Gate.SetMode(AppMode.Bisect);
        IReadOnlyList<MenuItemModel> inBisect = contributor.GetItems(Context(host, MenuRefKind.Tag, "v1"));
        Assert.Equal(3, inBisect.Count);
        Assert.All(inBisect, item => Assert.False(item.IsEnabled));
        Assert.All(inBisect, item => Assert.Equal(AppModeGate.BisectDisabledReason, item.DisabledReason));
    }

    [Fact]
    public async Task Deleting_a_tag_asks_with_the_danger_dialog_first()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        MenuItemModel delete = TagContributor(host).GetItems(Context(host, MenuRefKind.Tag, "v1"))[1];

        host.Dialogs.DangerResult = false;
        await Run(delete);
        Assert.Empty(host.TagCalls.Calls);

        host.Dialogs.DangerResult = true;
        await Run(delete);
        (string method, object?[] arguments) = host.TagCalls.Calls.Single();
        Assert.Equal("DeleteAsync", method);
        Assert.Equal("v1", arguments[1]);
        Assert.Equal("Delete tag v1?", host.Dialogs.Dangers[0].Title);
    }

    [Fact]
    public async Task Deleting_a_tag_on_the_remote_asks_through_the_safety_guard_and_only_then_calls_git()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        host.Refs.Refs = new RepoRefs([], [Remote("origin")], [], new RepoHeadInfo("main", GitObjectId.Empty), null);
        MenuItemModel delete = TagContributor(host).GetItems(Context(host, MenuRefKind.Tag, "v1"))[2];
        Assert.True(delete.IsDanger);

        host.Dialogs.DangerResult = false;
        await Run(delete);
        Assert.Empty(host.TagCalls.Calls);

        host.Dialogs.DangerResult = true;
        await Run(delete);
        (string method, object?[] arguments) = host.TagCalls.Calls.Single();
        Assert.Equal("DeleteRemoteAsync", method);
        Assert.Equal("origin", arguments[1]);
        Assert.Equal("v1", arguments[2]);
        Assert.Equal("Delete tag v1 on origin?", host.Dialogs.Dangers[1].Title);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Text.Contains("deleted on origin", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deleting_a_tag_on_the_remote_follows_its_own_toggle_not_the_branch_delete_one()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        host.Refs.Refs = new RepoRefs([], [Remote("origin")], [], new RepoHeadInfo("main", GitObjectId.Empty), null);
        host.Settings.Store.Update<SafetySettings>(current => current with { ConfirmDeleteBranch = false });
        MenuItemModel delete = TagContributor(host).GetItems(Context(host, MenuRefKind.Tag, "v1"))[2];

        host.Dialogs.DangerResult = false;
        await Run(delete);
        Assert.Single(host.Dialogs.Dangers);
        Assert.Empty(host.TagCalls.Calls);

        host.Settings.Store.Update<SafetySettings>(current => current with { ConfirmDeleteRemoteRef = false });
        await Run(delete);
        Assert.Single(host.Dialogs.Dangers);
        Assert.Equal("DeleteRemoteAsync", host.TagCalls.Calls.Single().Item1);
    }

    [Fact]
    public async Task Deleting_a_tag_on_the_remote_with_several_remotes_asks_which_one()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        host.Refs.Refs = new RepoRefs([], [Remote("origin"), Remote("fork")], [], new RepoHeadInfo("main", GitObjectId.Empty), null);
        host.Dialogs.ChoiceResult = 1;

        await Run(TagContributor(host).GetItems(Context(host, MenuRefKind.Tag, "v1"))[2]);

        (string method, object?[] arguments) = host.TagCalls.Calls.Single();
        Assert.Equal("DeleteRemoteAsync", method);
        Assert.Equal("fork", arguments[1]);
    }

    [Fact]
    public async Task Deleting_a_tag_on_the_remote_without_a_remote_only_warns()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        host.Refs.Refs = new RepoRefs([], [], [], new RepoHeadInfo("main", GitObjectId.Empty), null);

        await Run(TagContributor(host).GetItems(Context(host, MenuRefKind.Tag, "v1"))[2]);

        Assert.Empty(host.TagCalls.Calls);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Text.Contains("no remote", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pushing_a_tag_goes_to_the_only_remote_without_asking()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        host.Refs.Refs = new RepoRefs([], [Remote("origin")], [], new RepoHeadInfo("main", GitObjectId.Empty), null);

        await Run(TagContributor(host).GetItems(Context(host, MenuRefKind.Tag, "v1"))[0]);

        (string method, object?[] arguments) = host.TagCalls.Calls.Single();
        Assert.Equal("PushAsync", method);
        Assert.Equal("origin", arguments[1]);
        Assert.Equal("v1", arguments[2]);
    }

    [Fact]
    public async Task Pushing_a_tag_with_several_remotes_asks_which_one()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        host.Refs.Refs = new RepoRefs([], [Remote("origin"), Remote("fork")], [], new RepoHeadInfo("main", GitObjectId.Empty), null);
        host.Dialogs.ChoiceResult = 1;

        await Run(TagContributor(host).GetItems(Context(host, MenuRefKind.Tag, "v1"))[0]);

        Assert.Equal("fork", host.TagCalls.Calls.Single().Arguments[1]);
    }

    [Fact]
    public async Task Pushing_a_tag_without_a_remote_says_so()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));

        await Run(TagContributor(host).GetItems(Context(host, MenuRefKind.Tag, "v1"))[0]);

        Assert.Empty(host.TagCalls.Calls);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Text.Contains("no remote", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_pill_menu_gathers_every_contributor_and_maps_the_pill_kind()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        host.RefContributor.Items.Add(new MenuItemModel { Header = "Merge into current…", Group = "ref.integrate", Order = 20 });
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var tag = new HistoryRefPill(HistoryRefPillKind.Tag, "v1", "v1", "v1", HistoryTestGraph.IdOf("c1"));
        var remote = new HistoryRefPill(HistoryRefPillKind.RemoteBranch, "origin/x", "origin/x", "origin/x", HistoryTestGraph.IdOf("c1"));
        var detached = new HistoryRefPill(HistoryRefPillKind.DetachedHead, "HEAD", string.Empty, "HEAD", HistoryTestGraph.IdOf("c1"));

        Assert.Equal(["Merge into current…"], host.Model.BuildPillMenu(tag).Select(item => item.Header).ToArray());
        host.Model.BuildPillMenu(remote);

        Assert.Equal(MenuRefKind.Tag, host.RefContributor.Contexts[0].Kind);
        Assert.Equal(MenuRefKind.RemoteBranch, host.RefContributor.Contexts[1].Kind);
        Assert.Equal("origin/x", host.RefContributor.Contexts[1].Name);
        Assert.Empty(host.Model.BuildPillMenu(detached));
        Assert.Equal(2, host.RefContributor.Contexts.Count);
    }

    [Fact]
    public async Task In_bisect_mode_the_pill_menu_keeps_every_item_and_shows_it_disabled_with_the_reason()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(5));
        host.RefContributor.Items.Add(new MenuItemModel { Header = "Merge into current…", Group = "ref.integrate", Order = 20 });
        host.RefContributor.Items.Add(MenuItemModel.Submenu("More", [new MenuItemModel { Header = "Nested" }]) with { Group = "ref.integrate", Order = 21 });
        await host.Model.ActivateAsync(null, CancellationToken.None);
        var branch = new HistoryRefPill(HistoryRefPillKind.LocalBranch, "feature", "feature", "feature", HistoryTestGraph.IdOf("c1"));
        var detached = new HistoryRefPill(HistoryRefPillKind.DetachedHead, "HEAD", string.Empty, "HEAD", HistoryTestGraph.IdOf("c1"));
        Assert.All(host.Model.BuildPillMenu(branch), item => Assert.True(item.IsEnabled));

        host.Gate.SetMode(AppMode.Bisect);
        IReadOnlyList<MenuItemModel> items = host.Model.BuildPillMenu(branch);

        Assert.Equal(["Merge into current…", "More"], items.Select(item => item.Header).ToArray());
        Assert.All(items, item => Assert.False(item.IsEnabled));
        Assert.All(items, item => Assert.Equal(AppModeGate.BisectDisabledReason, item.DisabledReason));
        Assert.False(items[1].Children.Single().IsEnabled);
        Assert.Empty(host.Model.BuildPillMenu(detached));
    }

    [Fact]
    public async Task The_palette_offers_history_commands_that_work_while_the_page_shows()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(30));
        var source = new HistoryPaletteSource(host.Navigator, host.Actions);
        IReadOnlyList<PaletteCommand> commands = source.GetCommands();
        await host.Model.ActivateAsync(null, CancellationToken.None);

        Assert.Equal(commands.Count, commands.Select(command => command.Id).Distinct().Count());
        Assert.All(commands, command => Assert.Null(command.Gesture));
        Assert.All(commands, command => Assert.False(command.CheckAvailable()));

        host.Navigator.CurrentPage = host.Model;
        PaletteCommand allRefs = commands.Single(command => command.Id == "history.scope.all");
        PaletteCommand copy = commands.Single(command => command.Id == "history.commit.copysha");

        Assert.True(allRefs.CheckAvailable());
        Assert.False(copy.CheckAvailable());

        allRefs.Command.Execute(null);
        Assert.Equal(HistoryScopeKind.AllRefs, host.Model.Scope);
        await HistoryTestHost.WaitUntilAsync(() => host.Model.Rows.Count > 3);

        host.Model.SelectRow((HistoryRowViewModel)host.Model.Rows[3]!);
        Assert.True(copy.CheckAvailable());
        await ((IAsyncRelayCommand)copy.Command).ExecuteAsync(null);
        Assert.Equal(HistoryTestGraph.IdOf("c3").ToString(), host.Clipboard.Copied.Single());
    }

    [Fact]
    public async Task The_palette_goto_command_resolves_a_typed_ref_and_selects_the_commit()
    {
        using var host = new HistoryTestHost(HistoryTestGraph.Linear(30));
        host.Logs.Revisions["release"] = HistoryTestGraph.IdOf("c8");
        host.Dialogs.PromptResult = "release";
        var source = new HistoryPaletteSource(host.Navigator, host.Actions);
        await host.Model.ActivateAsync(null, CancellationToken.None);
        host.Navigator.CurrentPage = host.Model;

        await ((IAsyncRelayCommand)source.GetCommands().Single(command => command.Id == "history.goto").Command).ExecuteAsync(null);

        Assert.Equal(8, host.Model.SelectedCommit);
    }
}
