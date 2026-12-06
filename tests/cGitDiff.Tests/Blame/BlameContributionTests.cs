using System.Windows.Input;
using cGitDiff.AppModes;
using cGitDiff.Blame;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.History;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Tests.App;
using cGitDiff.Tests.History;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Blame;

/// <summary>The file menu entries and palette commands that open blame and file history.</summary>
public sealed class BlameContributionTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameAppHost host;
    private readonly AppModeGate gate = new();

    public BlameContributionTests()
    {
        host = new BlameAppHost(repo);
    }

    public void Dispose()
    {
        host.Dispose();
        repo.Dispose();
    }

    private async Task<BlameFileMenuContributor> ContributorAsync()
    {
        repo.CommitFile("src/a.txt", "1\n", "first");
        await host.FocusAsync();
        return new BlameFileMenuContributor(host.Launcher, host.Workspace, gate, new WindowingPageAccess());
    }

    [Fact]
    public async Task A_single_file_gets_blame_and_file_history_after_the_hosts_own_entries()
    {
        BlameFileMenuContributor contributor = await ContributorAsync();

        IReadOnlyList<MenuItemModel> items = contributor.GetItems(new MenuFileContext(host.Context, ["src/a.txt"], MenuFileSource.WorkingTree));

        Assert.Equal(["Blame", "File history"], items.Select(item => item.Header));
        Assert.Equal(["Ctrl+Shift+B", null], items.Select(item => item.ShortcutText));
        Assert.All(items, item => Assert.True(item.Order >= 100));
    }

    [Fact]
    public async Task The_diff_more_menu_names_the_entry_Blame_this_file()
    {
        BlameFileMenuContributor contributor = await ContributorAsync();
        var context = new MenuFileContext(host.Context, ["src/a.txt"], MenuFileSource.WorkingTree) { Surface = MenuFileSurface.DiffMore };

        IReadOnlyList<MenuItemModel> items = contributor.GetItems(context);

        Assert.Equal(["Blame this file", "File history"], items.Select(item => item.Header));
    }

    [Fact]
    public async Task The_diff_header_menu_asks_the_contributors_as_the_diff_more_menu()
    {
        BlameFileMenuContributor contributor = await ContributorAsync();
        using var real = new cGitDiff.Tests.Diff.DiffViewModelHarness(repo, [contributor]);
        var location = new DiffLocation(real.Repo, new DiffTarget.WorkingTreeVsIndex(), "src/a.txt", null);
        repo.Write("src/a.txt", "2\n");

        await real.ViewModel.LoadAsync(location, CancellationToken.None);
        IReadOnlyList<MenuItemModel> items = real.ViewModel.BuildMoreMenu();

        Assert.Contains(items, item => item.Header == "Blame this file");
        Assert.DoesNotContain(items, item => item.Header == "Blame");
    }

    [Fact]
    public async Task Several_files_or_no_repository_get_nothing()
    {
        BlameFileMenuContributor contributor = await ContributorAsync();
        var several = new MenuFileContext(host.Context, ["a.txt", "b.txt"], MenuFileSource.WorkingTree);
        var detached = new BlameFileMenuContributor(host.Launcher, new FakeWorkspace(), gate, new WindowingPageAccess());

        Assert.Empty(contributor.GetItems(several));
        Assert.Empty(detached.GetItems(new MenuFileContext(host.Context, ["a.txt"], MenuFileSource.WorkingTree)));
    }

    [Fact]
    public async Task In_bisect_mode_the_file_menu_shows_the_blame_and_history_entries_disabled_with_the_reason()
    {
        BlameFileMenuContributor contributor = await ContributorAsync();
        var context = new MenuFileContext(host.Context, ["src/a.txt"], MenuFileSource.WorkingTree);
        gate.SetMode(AppMode.Bisect);

        IReadOnlyList<MenuItemModel> items = contributor.GetItems(context);

        Assert.Equal(2, items.Count);
        Assert.All(items, item =>
        {
            Assert.False(item.IsEnabled);
            Assert.Equal(AppModeGate.BisectDisabledReason, item.DisabledReason);
        });

        gate.SetMode(AppMode.Normal);
        Assert.All(contributor.GetItems(context), item => Assert.True(item.IsEnabled));
    }

    [Fact]
    public async Task A_working_tree_or_index_file_is_blamed_in_the_working_copy_and_a_commit_file_at_that_commit()
    {
        BlameFileMenuContributor contributor = await ContributorAsync();
        GitObjectId commit = repo.Head;

        foreach (MenuFileSource source in new[] { MenuFileSource.WorkingTree, MenuFileSource.Index, MenuFileSource.Commit(commit) })
        {
            var items = contributor.GetItems(new MenuFileContext(host.Context, ["src/a.txt"], source));
            await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)items[0].Command!).ExecuteAsync(null);
            await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)items[1].Command!).ExecuteAsync(null);
        }

        var navigations = host.Navigator.Navigations;
        Assert.Equal(new BlamePageRequest("src/a.txt", null, null), navigations[0].Parameter);
        Assert.Equal(new HistoryFilePageRequest("src/a.txt", null), navigations[1].Parameter);
        Assert.Equal(new BlamePageRequest("src/a.txt", null, null), navigations[2].Parameter);
        Assert.Equal(new BlamePageRequest("src/a.txt", commit.ToString(), null), navigations[4].Parameter);
        Assert.Equal(new HistoryFilePageRequest("src/a.txt", commit.ToString()), navigations[5].Parameter);
        Assert.Equal([WorkspacePageKeys.Blame, WorkspacePageKeys.FileHistory], [navigations[0].Key, navigations[1].Key]);
    }

    [Fact]
    public void The_palette_declares_ctrl_shift_b_once_and_no_command_is_bisect_safe()
    {
        var palette = new BlamePaletteCommands(host.Launcher, new BlameFocusedFile(host.Navigator, new DiffActiveView()), host.Toasts);

        IReadOnlyList<PaletteCommand> commands = palette.GetCommands();

        Assert.Equal(["blame.file", "blame.fileHistory", "blame.find"], commands.Select(command => command.Id));
        Assert.Equal([Key.B, Key.None, Key.None], commands.Select(command => command.Gesture?.Key ?? Key.None));
        Assert.Equal(ModifierKeys.Control | ModifierKeys.Shift, commands[0].Gesture!.Modifiers);
        Assert.All(commands, command => Assert.False(command.IsBisectSafe));
    }

    [Fact]
    public void Without_a_focused_file_the_commands_are_hidden_and_running_one_explains_why()
    {
        var palette = new BlamePaletteCommands(host.Launcher, new BlameFocusedFile(host.Navigator, new DiffActiveView()), host.Toasts);
        PaletteCommand blame = palette.GetCommands()[0];

        blame.Command.Execute(null);

        Assert.False(blame.CheckAvailable());
        Assert.Single(host.Toasts.Toasts);
        Assert.Empty(host.Navigator.Navigations);
    }

    [Fact]
    public async Task The_diff_touched_last_decides_the_file_and_the_commit_it_is_shown_at()
    {
        var active = new DiffActiveView();
        var diff = new DiffViewModel();
        active.Activate(diff);
        var palette = new BlamePaletteCommands(host.Launcher, new BlameFocusedFile(host.Navigator, active), host.Toasts);
        PaletteCommand blame = palette.GetCommands()[0];
        GitObjectId commit = GitObjectId.Parse(new string('a', 40));
        await host.FocusAsync();

        diff.Location = new DiffLocation(FakeWorkspace.MakeRepo("x"), new DiffTarget.CommitVsFirstParent(commit), "src/b.txt", null);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)blame.Command).ExecuteAsync(null);
        diff.Location = new DiffLocation(FakeWorkspace.MakeRepo("x"), new DiffTarget.IndexVsHead(), "src/c.txt", null);
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)blame.Command).ExecuteAsync(null);

        Assert.True(blame.CheckAvailable());
        Assert.Equal(new BlamePageRequest("src/b.txt", commit.ToString(), null), host.Navigator.Navigations[0].Parameter);
        Assert.Equal(new BlamePageRequest("src/c.txt", null, null), host.Navigator.Navigations[1].Parameter);
    }

    [Theory]
    [InlineData("range", "feature")]
    [InlineData("disk", null)]
    [InlineData("stash", "stash@{2}")]
    public void A_range_is_shown_at_its_newer_side_a_stash_at_its_entry_and_the_disk_at_no_revision(string kind, string? expected)
    {
        DiffTarget target = kind switch
        {
            "range" => new DiffTarget.CommitRange("main", "feature", true),
            "disk" => new DiffTarget.CommitVsWorkingTree("HEAD"),
            _ => new DiffTarget.StashChanges(2),
        };

        Assert.Equal(expected, BlameFocusedFile.RevisionOf(target));
    }

    [Fact]
    public async Task On_the_file_history_page_the_picked_commit_and_the_name_it_had_there_are_the_focus()
    {
        repo.CommitFile("a.txt", "one\ntwo\nthree\n", "add");
        repo.Rename("a.txt", "b.txt");
        repo.Commit("rename");
        await host.FocusAsync();
        HistoryFilePageViewModel page = host.CreateFileHistoryPage();
        await page.ActivateAsync(new HistoryFilePageRequest("b.txt", null), CancellationToken.None);
        await BlameAppHost.SettleAsync(page.Diff);
        page.SelectedRow = page.Rows[1];
        await BlameAppHost.SettleAsync(page.Diff);
        var navigator = new HistoryFakeNavigator { CurrentPage = page };
        var focus = new BlameFocusedFile(navigator, new DiffActiveView());

        BlameFileFocus? resolved = focus.Resolve();

        Assert.Equal(new BlameFileFocus("a.txt", page.Rows[1].Entry.Header.Id.ToString()), resolved);
    }

    [Fact]
    public async Task A_commit_source_without_a_commit_id_gets_no_entries_instead_of_the_working_copy()
    {
        BlameFileMenuContributor contributor = await ContributorAsync();

        IReadOnlyList<MenuItemModel> items = contributor.GetItems(new MenuFileContext(host.Context, ["src/a.txt"], MenuFileSource.Commit(default)));

        Assert.Empty(items);
    }
}
