using System.Windows;
using System.Windows.Input;
using cGitDiff.AppModes;
using cGitDiff.Blame;
using cGitDiff.Compare;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Repo;
using cGitDiff.Diff;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Picker;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Blame;
using cGitDiff.Tests.History;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Compare;

/// <summary>The menu entries and palette commands that open Compare windows, and the keys that make asking again bring one forward.</summary>
public sealed class CompareContributionTests : IDisposable
{
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameAppHost host;
    private readonly KeyRecordingWindows windows = new();
    private readonly CompareWindowRegistry registry = new();
    private readonly CompareLauncher launcher;
    private readonly AppModeGate gate = new();

    public CompareContributionTests()
    {
        host = new BlameAppHost(repo);
        launcher = new CompareLauncher(windows, host.Workspace, host.Kit.Logs, registry);
    }

    public void Dispose()
    {
        host.Dispose();
        repo.Dispose();
    }

    private static MenuCommitContext Context(RepoContext context, GitObjectId? head, params GitObjectId[] selected)
    {
        return new MenuCommitContext(context, selected, head);
    }

    [Fact]
    public async Task Asking_for_the_same_pair_again_brings_the_open_window_forward_and_another_pair_opens_a_new_one()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        await host.FocusAsync();

        launcher.Open(new CompareSpec("main", "feature", true));
        launcher.Open(new CompareSpec("main", "feature", false));
        launcher.Open(new CompareSpec("main", "other", true));

        Assert.Equal(2, windows.Keys.Count);
        Assert.NotEqual(windows.Keys[0], windows.Keys[1]);
        Assert.All(windows.Keys, key => Assert.StartsWith(WindowingKeys.ComparePrefix, key, StringComparison.Ordinal));
        Assert.Equal([windows.Keys[0]], windows.Activated);
    }

    [Fact]
    public async Task The_window_key_tells_two_repositories_apart_and_a_commit_against_the_disk_has_its_own()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        await host.FocusAsync();
        RepoContext other = FakeWorkspace.MakeRepo("some-other-repo");

        string here = CompareKey.For(host.Context, new CompareSpec("main", "feature", true));
        string elsewhere = CompareKey.For(other, new CompareSpec("main", "feature", true));
        string disk = CompareKey.For(host.Context, new CompareSpec("main", null, false));

        Assert.NotEqual(here, elsewhere);
        Assert.NotEqual(here, disk);
        Assert.Contains("main...uncommitted@", disk, StringComparison.Ordinal);
    }

    [Fact]
    public void The_title_reads_a_dots_b_or_a_against_the_files_and_shortens_commit_ids()
    {
        string sha = "0123456789abcdef0123456789abcdef01234567";

        Assert.Equal("main...feature — Compare — repo", CompareKey.TitleOf(new CompareSpec("main", "feature", true), "repo"));
        Assert.Equal("main..feature — Compare — repo", CompareKey.TitleOf(new CompareSpec("main", "feature", false), "repo"));
        Assert.Equal("0123456...HEAD — Compare — repo", CompareKey.TitleOf(new CompareSpec(sha, "HEAD", true), "repo"));
        Assert.Equal("0123456 ↔ uncommitted files — Compare — repo", CompareKey.TitleOf(new CompareSpec(sha, null, false), "repo"));
    }

    [Fact]
    public void Nothing_opens_while_no_repository_is_focused()
    {
        launcher.Open(new CompareSpec("main", "feature", true));

        Assert.Empty(windows.Keys);
        Assert.False(launcher.CanOpen);
    }

    [Fact]
    public async Task Two_selected_commits_open_tree_to_tree_with_the_older_one_first_whatever_the_selection_order()
    {
        GitObjectId older = repo.CommitFile("a.txt", "1\n", "older");
        GitObjectId newer = repo.CommitFile("a.txt", "2\n", "newer");
        await host.FocusAsync();

        await launcher.OpenCommitsAsync(newer, older);
        await launcher.OpenCommitsAsync(older, newer);

        Assert.Single(windows.Keys);
        Assert.True(registry.TryFind(CompareKey.For(host.Context, new CompareSpec(older.ToString(), newer.ToString(), false)), out _));
    }

    [Fact]
    public async Task The_commit_menu_offers_head_and_disk_for_one_commit_and_the_pair_for_two()
    {
        GitObjectId first = repo.CommitFile("a.txt", "1\n", "first");
        GitObjectId second = repo.CommitFile("a.txt", "2\n", "second");
        await host.FocusAsync();
        var contributor = new CompareCommitMenuContributor(launcher, host.Workspace, gate);

        IReadOnlyList<MenuItemModel> one = contributor.GetItems(Context(host.Context, second, first));
        IReadOnlyList<MenuItemModel> two = contributor.GetItems(Context(host.Context, second, first, second));
        IReadOnlyList<MenuItemModel> none = contributor.GetItems(Context(host.Context, second));

        Assert.Equal(["Compare with HEAD", "Compare with uncommitted files", "Compare…"], one.Select(item => item.Header));
        Assert.Equal(["Compare these 2 commits"], two.Select(item => item.Header));
        Assert.Empty(none);
        Assert.All(one.Concat(two), item => Assert.True(item.Order >= 100));
        Assert.Distinct(one.Concat(two).Select(item => item.Order));
    }

    [Fact]
    public async Task The_head_commit_cannot_be_compared_with_head()
    {
        GitObjectId head = repo.CommitFile("a.txt", "1\n", "first");
        await host.FocusAsync();
        var contributor = new CompareCommitMenuContributor(launcher, host.Workspace, gate);

        IReadOnlyList<MenuItemModel> items = contributor.GetItems(Context(host.Context, head, head));

        Assert.False(items[0].IsEnabled);
        Assert.NotNull(items[0].DisabledReason);
        Assert.True(items[1].IsEnabled);
        Assert.True(items[2].IsEnabled);
    }

    [Fact]
    public async Task The_commit_menu_items_open_the_windows_of_their_pairs()
    {
        GitObjectId first = repo.CommitFile("a.txt", "1\n", "first");
        GitObjectId second = repo.CommitFile("a.txt", "2\n", "second");
        await host.FocusAsync();
        var contributor = new CompareCommitMenuContributor(launcher, host.Workspace, gate);

        var items = contributor.GetItems(Context(host.Context, second, first));
        items[0].Command!.Execute(null);
        items[1].Command!.Execute(null);

        Assert.Equal(2, windows.Keys.Count);
        Assert.True(registry.TryFind(CompareKey.For(host.Context, new CompareSpec(first.ToString(), "HEAD", true)), out _));
        Assert.True(registry.TryFind(CompareKey.For(host.Context, new CompareSpec(first.ToString(), null, false)), out _));
    }

    [Fact]
    public async Task Compare_with_a_ref_to_pick_comes_right_after_compare_with_uncommitted_files_and_opens_the_commit_alone()
    {
        GitObjectId first = repo.CommitFile("a.txt", "1\n", "first");
        GitObjectId second = repo.CommitFile("a.txt", "2\n", "second");
        await host.FocusAsync();
        var contributor = new CompareCommitMenuContributor(launcher, host.Workspace, gate);

        IReadOnlyList<MenuItemModel> items = contributor.GetItems(Context(host.Context, second, first));
        MenuItemModel pick = items[2];
        pick.Command!.Execute(null);

        Assert.Equal(("Compare…", CompareCommitMenuContributor.Group), (pick.Header, pick.Group));
        Assert.True(items[1].Order < pick.Order);
        Assert.Single(windows.Keys);
        Assert.True(registry.TryFind(CompareKey.For(host.Context, new CompareSpec(first.ToString(), string.Empty, true)), out _));
    }

    [Fact]
    public void A_scope_without_a_repository_adds_nothing_to_any_menu()
    {
        RepoContext none = FakeWorkspace.MakeRepo("x");
        var commits = new CompareCommitMenuContributor(launcher, host.Workspace, gate);
        var refs = new CompareRefMenuContributor(launcher, host.Workspace, gate);

        Assert.Empty(commits.GetItems(Context(none, null, GitObjectId.Parse(new string('1', 40)))));
        Assert.Empty(refs.GetItems(new MenuRefContext(none, MenuRefKind.LocalBranch, "feature", GitObjectId.Parse(new string('1', 40)))));
    }

    [Fact]
    public async Task The_ref_menu_offers_compare_with_current_for_branches_and_remotes_after_merge_and_rebase_and_not_for_tags()
    {
        GitObjectId id = repo.CommitFile("a.txt", "1\n", "first");
        await host.FocusAsync();
        var contributor = new CompareRefMenuContributor(launcher, host.Workspace, gate);

        var local = contributor.GetItems(new MenuRefContext(host.Context, MenuRefKind.LocalBranch, "feature", id));
        var remote = contributor.GetItems(new MenuRefContext(host.Context, MenuRefKind.RemoteBranch, "origin/main", id));
        var tag = contributor.GetItems(new MenuRefContext(host.Context, MenuRefKind.Tag, "v1", id));
        local[0].Command!.Execute(null);

        Assert.Equal(["Compare with current", "Compare…"], local.Select(item => item.Header));
        Assert.Equal((PickerRefMenuGroups.Integrate, PickerRefMenuGroups.CompareWithCurrentOrder), (local[0].Group, local[0].Order));
        Assert.True(PickerRefMenuGroups.MergeOrder < PickerRefMenuGroups.RebaseOrder && PickerRefMenuGroups.RebaseOrder < local[0].Order && local[0].Order < local[1].Order);
        Assert.Equal(["Compare with current", "Compare…"], remote.Select(item => item.Header));
        Assert.Empty(tag);
        Assert.True(registry.TryFind(CompareKey.For(host.Context, new CompareSpec("feature", "HEAD", true)), out _));
    }

    [Fact]
    public async Task Compare_with_a_ref_to_pick_comes_right_after_compare_with_current_and_opens_the_branch_alone()
    {
        GitObjectId id = repo.CommitFile("a.txt", "1\n", "first");
        await host.FocusAsync();
        var contributor = new CompareRefMenuContributor(launcher, host.Workspace, gate);

        MenuItemModel local = contributor.GetItems(new MenuRefContext(host.Context, MenuRefKind.LocalBranch, "feature", id))[1];
        MenuItemModel remote = contributor.GetItems(new MenuRefContext(host.Context, MenuRefKind.RemoteBranch, "origin/main", id))[1];
        local.Command!.Execute(null);
        remote.Command!.Execute(null);

        Assert.Equal(("Compare…", PickerRefMenuGroups.Integrate, PickerRefMenuGroups.ComparePickOrder), (local.Header, local.Group, local.Order));
        Assert.Equal(2, windows.Keys.Count);
        Assert.True(registry.TryFind(CompareKey.For(host.Context, new CompareSpec("feature", string.Empty, true)), out _));
        Assert.True(registry.TryFind(CompareKey.For(host.Context, new CompareSpec("origin/main", string.Empty, true)), out _));
    }

    [Fact]
    public async Task Asking_again_for_a_branch_whose_window_waits_for_its_second_side_brings_that_window_forward()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        await host.FocusAsync();

        launcher.OpenFrom("feature");
        launcher.OpenFrom("feature");
        launcher.Open(new CompareSpec("feature", "HEAD", true));
        launcher.Open(new CompareSpec("feature", null, false));

        Assert.Equal(3, windows.Keys.Count);
        Assert.Equal([windows.Keys[0]], windows.Activated);
    }

    [Fact]
    public void A_window_that_waits_for_its_second_side_is_titled_by_its_first_alone()
    {
        Assert.Equal("feature — Compare — repo", CompareKey.TitleOf(new CompareSpec("feature", string.Empty, true), "repo"));
        Assert.Equal("feature — Compare — repo", CompareKey.TitleOf(new CompareSpec("feature", string.Empty, false), "repo"));
    }

    [Fact]
    public async Task The_palette_command_opens_the_default_branch_against_the_current_one()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.CheckoutNew("feature");
        await host.FocusAsync();
        var palette = new ComparePaletteCommands(launcher, host.Workspace, new RepoRefService(host.Kit.Context.Clients));

        PaletteCommand command = Assert.Single(palette.GetCommands());
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)command.Command).ExecuteAsync(null);

        Assert.Equal("compare.refs", command.Id);
        Assert.False(command.IsBisectSafe);
        Assert.True(command.CheckAvailable());
        Assert.Single(windows.Keys);
        Assert.True(registry.TryFind(CompareKey.For(host.Context, new CompareSpec("main", "HEAD", true)), out _));
    }

    [Fact]
    public async Task The_palette_command_compares_against_the_branch_the_repository_setting_names_instead_of_the_automatic_one()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.Branch("develop");
        repo.CheckoutNew("feature");
        await host.FocusAsync();
        await new RepoDefaultBranchService(host.Kit.Context.Clients).SetAsync(host.Context, "main", CancellationToken.None);
        var palette = new ComparePaletteCommands(launcher, host.Workspace, new RepoRefService(host.Kit.Context.Clients));

        PaletteCommand command = Assert.Single(palette.GetCommands());
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)command.Command).ExecuteAsync(null);

        Assert.True(registry.TryFind(CompareKey.For(host.Context, new CompareSpec("main", "HEAD", true)), out _));
        Assert.False(registry.TryFind(CompareKey.For(host.Context, new CompareSpec("develop", "HEAD", true)), out _));
    }

    [Fact]
    public async Task In_bisect_mode_the_commit_menu_shows_the_compare_entries_disabled_with_the_reason()
    {
        GitObjectId first = repo.CommitFile("a.txt", "1\n", "first");
        GitObjectId second = repo.CommitFile("a.txt", "2\n", "second");
        await host.FocusAsync();
        var contributor = new CompareCommitMenuContributor(launcher, host.Workspace, gate);
        gate.SetMode(AppMode.Bisect);

        var one = contributor.GetItems(Context(host.Context, second, first));
        var two = contributor.GetItems(Context(host.Context, second, first, second));

        Assert.NotEmpty(one);
        Assert.NotEmpty(two);
        Assert.All(one.Concat(two), item =>
        {
            Assert.False(item.IsEnabled);
            Assert.Equal(AppModeGate.BisectDisabledReason, item.DisabledReason);
        });
    }

    [Fact]
    public async Task In_bisect_mode_the_ref_menu_shows_the_compare_entries_disabled_with_the_reason()
    {
        GitObjectId id = repo.CommitFile("a.txt", "1\n", "first");
        await host.FocusAsync();
        var contributor = new CompareRefMenuContributor(launcher, host.Workspace, gate);
        gate.SetMode(AppMode.Bisect);

        var local = contributor.GetItems(new MenuRefContext(host.Context, MenuRefKind.LocalBranch, "feature", id));
        var remote = contributor.GetItems(new MenuRefContext(host.Context, MenuRefKind.RemoteBranch, "origin/main", id));

        Assert.Equal(2, local.Count);
        Assert.Equal(2, remote.Count);
        Assert.All(local.Concat(remote), item =>
        {
            Assert.False(item.IsEnabled);
            Assert.Equal(AppModeGate.BisectDisabledReason, item.DisabledReason);
        });
    }

    [Fact]
    public async Task The_menus_come_back_when_bisect_ends()
    {
        GitObjectId id = repo.CommitFile("a.txt", "1\n", "first");
        await host.FocusAsync();
        var contributor = new CompareRefMenuContributor(launcher, host.Workspace, gate);
        gate.SetMode(AppMode.Bisect);
        gate.SetMode(AppMode.Normal);

        var items = contributor.GetItems(new MenuRefContext(host.Context, MenuRefKind.LocalBranch, "feature", id));

        Assert.Equal(2, items.Count);
        Assert.All(items, item => Assert.True(item.IsEnabled));
    }

    private sealed class KeyRecordingWindows : IWindowingService
    {
        public List<string> Keys { get; } = [];

        public List<string> Activated { get; } = [];

        public Task<bool> OpenShellAsync(string path) => Task.FromResult(true);

        public Task<bool> FocusWorktreeAsync(IWorkspace requester, string path) => Task.FromResult(true);

        public void ShowShellOrActivate()
        {
        }

        public void ShowSettings()
        {
        }

        public void ShowAbout()
        {
        }

        public bool TryActivate(string key)
        {
            bool isOpen = Keys.Contains(key);

            if (isOpen)
            {
                Activated.Add(key);
            }

            return isOpen;
        }

        public TWindow OpenOrActivate<TWindow>(string key)
            where TWindow : Window
        {
            if (!Keys.Contains(key))
            {
                Keys.Add(key);
            }

            return null!;
        }

        public TWindow OpenOrActivate<TWindow>(string key, Action<TWindow, IServiceProvider> initialize)
            where TWindow : Window
        {
            return OpenOrActivate<TWindow>(key);
        }
    }
}
