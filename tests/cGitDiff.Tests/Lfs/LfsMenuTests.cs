using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;
using cGitDiff.Lfs;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Tests.App;
using cGitDiff.Tests.RepoSettings;

namespace cGitDiff.Tests.Lfs;

public sealed class LfsMenuTests : IDisposable
{
    private static readonly RepoContext Repo = FakeWorkspace.MakeRepo("lfsmenu");

    private readonly RepoSettingsTestKit kit = new();
    private readonly FakeLfsService lfs = new();
    private readonly FakeLfsLookup lookup = new();
    private readonly AppModeGate gate = new();
    private readonly LfsFileMenuContributor contributor;

    public LfsMenuTests()
    {
        kit.Workspace.Focus(Repo);
        contributor = new LfsFileMenuContributor(lookup, new LfsActions(kit.Workspace, lfs, kit.Runner, kit.Dialogs, kit.Toasts), gate);
    }

    public void Dispose()
    {
        kit.Dispose();
    }

    private IReadOnlyList<MenuItemModel> ItemsFor(params string[] paths)
    {
        return contributor.GetItems(new MenuFileContext(Repo, paths, MenuFileSource.WorkingTree));
    }

    [Fact]
    public void A_tracked_unlocked_file_offers_lock_only()
    {
        lookup.Known["a.psd"] = new LfsMark(true, null, false);

        IReadOnlyList<MenuItemModel> items = ItemsFor("a.psd");

        MenuItemModel item = Assert.Single(items);
        Assert.Equal("Lock (Git LFS)", item.Header);
        Assert.Equal(LfsFileMenuContributor.LockOrder, item.Order);
    }

    [Fact]
    public async Task Lock_runs_for_the_paths_that_can_be_locked()
    {
        lookup.Known["a.psd"] = new LfsMark(true, null, false);
        lookup.Known["b.psd"] = new LfsMark(true, "me", true);

        MenuItemModel item = Assert.Single(ItemsFor("a.psd", "b.psd"), entry => entry.Order == LfsFileMenuContributor.LockOrder);
        await ((IAsyncRelayCommand)item.Command!).ExecuteAsync(null);

        Assert.Equal(["lock a.psd"], lfs.Calls);
    }

    [Fact]
    public void My_own_lock_offers_unlock()
    {
        lookup.Known["a.psd"] = new LfsMark(true, "me", true);

        MenuItemModel item = Assert.Single(ItemsFor("a.psd"));

        Assert.Equal("Unlock (Git LFS)", item.Header);
    }

    [Fact]
    public void Somebody_elses_lock_offers_a_danger_styled_force_unlock()
    {
        lookup.Known["a.psd"] = new LfsMark(true, "Alice", false);

        MenuItemModel item = Assert.Single(ItemsFor("a.psd"));

        Assert.Equal("Force unlock (locked by Alice)…", item.Header);
        Assert.True(item.IsDanger);
    }

    [Fact]
    public void Force_unlock_names_every_owner_once()
    {
        lookup.Known["a.psd"] = new LfsMark(true, "Alice", false);
        lookup.Known["b.psd"] = new LfsMark(true, "Bob", false);
        lookup.Known["c.psd"] = new LfsMark(true, "alice", false);

        MenuItemModel item = Assert.Single(ItemsFor("a.psd", "b.psd", "c.psd"));

        Assert.Equal("Force unlock (locked by Alice, Bob)…", item.Header);
    }

    [Fact]
    public void A_file_with_an_untracked_extension_offers_to_track_it()
    {
        lookup.Known["art/logo.psd"] = null;

        MenuItemModel item = Assert.Single(ItemsFor("art/logo.psd"));

        Assert.Equal("Track *.psd with Git LFS", item.Header);
        Assert.Equal(LfsFileMenuContributor.TrackOrder, item.Order);
    }

    [Fact]
    public void Several_extensions_become_a_submenu_in_sorted_order()
    {
        lookup.Known["b.zip"] = null;
        lookup.Known["a.psd"] = null;

        MenuItemModel item = Assert.Single(ItemsFor("b.zip", "a.psd"));

        Assert.Equal("Track with Git LFS", item.Header);
        Assert.Equal(["Track *.psd with Git LFS", "Track *.zip with Git LFS"], item.Children.Select(child => child.Header));
    }

    [Fact]
    public async Task Track_from_the_menu_tracks_the_extension_pattern()
    {
        lookup.Known["a.psd"] = null;

        MenuItemModel item = Assert.Single(ItemsFor("a.psd"));
        await ((IAsyncRelayCommand)item.Command!).ExecuteAsync(null);

        Assert.Equal(["track *.psd"], lfs.Calls);
    }

    [Theory]
    [InlineData("Makefile")]
    [InlineData(".gitignore")]
    [InlineData("folder/")]
    public void Files_without_an_extension_and_folders_offer_nothing(string path)
    {
        lookup.Known[path] = null;

        Assert.Empty(ItemsFor(path));
    }

    [Fact]
    public void A_file_the_lookup_never_saw_is_offered_the_track_item_only()
    {
        MenuItemModel item = Assert.Single(ItemsFor("new.bin"));

        Assert.Equal("Track *.bin with Git LFS", item.Header);
    }

    [Fact]
    public void In_bisect_mode_the_lfs_items_stay_in_the_menu_disabled_with_the_reason()
    {
        lookup.Known["a.psd"] = new LfsMark(true, null, false);
        lookup.Known["b.zip"] = null;
        lookup.Known["c.psd"] = new LfsMark(true, "Alice", false);
        gate.SetMode(AppMode.Bisect);

        IReadOnlyList<MenuItemModel> items = ItemsFor("a.psd", "b.zip", "c.psd");

        Assert.Equal(3, items.Count);
        Assert.All(items, item => Assert.False(item.IsEnabled));
        Assert.All(items, item => Assert.Equal("Not available in bisect mode", item.DisabledReason));
    }

    [Fact]
    public void In_normal_mode_the_lfs_items_are_enabled_without_a_reason()
    {
        lookup.Known["a.psd"] = new LfsMark(true, null, false);

        MenuItemModel item = Assert.Single(ItemsFor("a.psd"));

        Assert.True(item.IsEnabled);
        Assert.Null(item.DisabledReason);
    }

    [Fact]
    public void The_sync_invalidates_the_locks_after_ref_and_config_changes_only()
    {
        using var sync = new LfsWorkspaceSync(kit.Workspace, lfs);

        kit.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        Assert.DoesNotContain("invalidate", lfs.Calls);

        kit.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        kit.Workspace.RequestRefresh(RepoChangeFlags.Config);

        Assert.Equal(2, lfs.Calls.Count(call => call == "invalidate"));
    }

    [Fact]
    public void New_locks_ask_for_a_working_tree_refresh_that_does_not_invalidate_again()
    {
        using var sync = new LfsWorkspaceSync(kit.Workspace, lfs);
        kit.Workspace.Refreshes.Clear();

        lfs.RaiseLocksChanged(Repo);

        Assert.Equal([RepoChangeFlags.WorkingTree], kit.Workspace.Refreshes);
        Assert.DoesNotContain("invalidate", lfs.Calls);
    }

    [Fact]
    public void Locks_of_another_repository_do_not_refresh_this_window()
    {
        using var sync = new LfsWorkspaceSync(kit.Workspace, lfs);
        kit.Workspace.Refreshes.Clear();

        lfs.RaiseLocksChanged(FakeWorkspace.MakeRepo("elsewhere"));

        Assert.Empty(kit.Workspace.Refreshes);
    }

    [Fact]
    public void A_disposed_sync_listens_no_more()
    {
        var sync = new LfsWorkspaceSync(kit.Workspace, lfs);
        sync.Dispose();
        kit.Workspace.Refreshes.Clear();

        lfs.RaiseLocksChanged(Repo);
        kit.Workspace.RequestRefresh(RepoChangeFlags.Refs);

        Assert.DoesNotContain("invalidate", lfs.Calls);
        Assert.DoesNotContain(RepoChangeFlags.WorkingTree, kit.Workspace.Refreshes);
    }

    [Fact]
    public void The_palette_commands_are_unique_and_never_bisect_safe()
    {
        var actions = new LfsActions(kit.Workspace, lfs, kit.Runner, kit.Dialogs, kit.Toasts);
        using var sync = new LfsWorkspaceSync(kit.Workspace, lfs);

        IReadOnlyList<PaletteCommand> commands = new LfsPaletteCommands(actions, sync).GetCommands();

        Assert.Equal([LfsPaletteCommands.LockId, LfsPaletteCommands.UnlockId, LfsPaletteCommands.TrackId, LfsPaletteCommands.UntrackId], commands.Select(command => command.Id));
        Assert.All(commands, command => Assert.False(command.IsBisectSafe));
        Assert.All(commands, command => Assert.True(command.CheckAvailable()));
        kit.Workspace.Focus(null);
        Assert.All(commands, command => Assert.False(command.CheckAvailable()));
    }
}
