using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Submodule;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Submodule;
using cGitDiff.Tests.Pickers;
using cGitDiff.Tests.RepoSettings;

namespace cGitDiff.Tests.Submodule;

public sealed class SubmoduleAppTests : IDisposable
{
    private const string Folder = "libs/inner";

    private readonly RepoSettingsTestKit kit = new();
    private readonly SubmoduleService service = new(GitTestContext.Shared.Clients);
    private readonly FakePickerWindows windows = new();
    private readonly TempRepo inner = TempRepo.Init();
    private readonly TempRepo outer = TempRepo.Init();

    public SubmoduleAppTests()
    {
        inner.CommitFile("lib.txt", "library\n", "library");
        outer.CommitFile("app.txt", "app\n", "app");
        outer.Git("submodule", "add", inner.Path, Folder);
        outer.Git("commit", "-m", "add the submodule");
    }

    public void Dispose()
    {
        kit.Dispose();
        outer.Dispose();
        inner.Dispose();
    }

    private SubmoduleActions CreateActions(SubmoduleCatalog catalog)
    {
        return new SubmoduleActions(kit.Workspace, service, catalog, kit.Runner, kit.Dialogs, kit.Toasts, windows);
    }

    [Fact]
    public async Task The_catalog_reads_the_submodules_when_the_window_focuses_a_repository()
    {
        using var catalog = new SubmoduleCatalog(kit.Workspace, service);
        Assert.Empty(catalog.Current);

        await kit.OpenAsync(outer);
        await catalog.RefreshAsync();

        SubmoduleInfo submodule = Assert.Single(catalog.Current);
        Assert.Equal(Folder, submodule.RelativePath);
        Assert.Null(catalog.Problem);
    }

    [Fact]
    public async Task Overlapping_refreshes_cancel_the_older_ones_and_all_finish_without_failing()
    {
        await kit.OpenAsync(outer);
        using var catalog = new SubmoduleCatalog(kit.Workspace, service);

        await Task.WhenAll(catalog.RefreshAsync(), catalog.RefreshAsync(), catalog.RefreshAsync());

        Assert.Single(catalog.Current);
        Assert.Null(catalog.Problem);
    }

    [Fact]
    public async Task The_catalog_empties_when_the_window_closes_the_repository()
    {
        await kit.OpenAsync(outer);
        using var catalog = new SubmoduleCatalog(kit.Workspace, service);
        await catalog.RefreshAsync();
        Assert.Single(catalog.Current);

        kit.Workspace.Focus(null);
        await catalog.RefreshAsync();

        Assert.Empty(catalog.Current);
    }

    [Fact]
    public async Task The_menu_lists_each_submodule_with_open_update_and_an_update_all_entry()
    {
        RepoContext repo = await kit.OpenAsync(outer);
        using var catalog = new SubmoduleCatalog(kit.Workspace, service);
        await catalog.RefreshAsync();
        var contributor = new SubmoduleShellMenuContributor(catalog, CreateActions(catalog), new AppModeGate());

        MenuItemModel submenu = Assert.Single(contributor.GetItems(new MenuShellContext(repo)));

        Assert.Equal("Submodules", submenu.Header);
        MenuItemModel entry = submenu.Children[0];
        Assert.Equal(Folder, entry.Header);
        Assert.Equal(["Open", "Update"], entry.Children.Select(child => child.Header));
        Assert.True(entry.Children[0].IsEnabled);
        Assert.Equal("Initialize and update all", submenu.Children[^1].Header);
    }

    [Fact]
    public async Task An_uninitialized_submodule_cannot_be_opened_but_can_be_initialized()
    {
        using TempRepo clone = TempRepo.CloneOf(outer);
        RepoContext repo = await kit.OpenAsync(clone);
        using var catalog = new SubmoduleCatalog(kit.Workspace, service);
        await catalog.RefreshAsync();
        var contributor = new SubmoduleShellMenuContributor(catalog, CreateActions(catalog), new AppModeGate());

        MenuItemModel entry = Assert.Single(contributor.GetItems(new MenuShellContext(repo))).Children[0];

        Assert.Equal($"{Folder} (not initialized)", entry.Header);
        Assert.False(entry.Children[0].IsEnabled);
        Assert.Equal("Initialize and update", entry.Children[1].Header);
    }

    [Fact]
    public async Task Open_switches_this_window_to_the_submodule_folder()
    {
        RepoContext repo = await kit.OpenAsync(outer);
        using var catalog = new SubmoduleCatalog(kit.Workspace, service);
        await catalog.RefreshAsync();

        await CreateActions(catalog).OpenAsync(catalog.Current[0]);

        Assert.Equal([catalog.Current[0].FullPathIn(repo)], windows.Focused);
    }

    [Fact]
    public async Task Open_on_an_uninitialized_submodule_only_warns()
    {
        using TempRepo clone = TempRepo.CloneOf(outer);
        await kit.OpenAsync(clone);
        using var catalog = new SubmoduleCatalog(kit.Workspace, service);
        await catalog.RefreshAsync();

        await CreateActions(catalog).OpenAsync(catalog.Current[0]);

        Assert.Empty(windows.Focused);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text.Contains("not initialized"));
    }

    [Fact]
    public async Task Update_with_init_checks_the_submodule_out_and_refreshes_the_catalog()
    {
        using TempRepo clone = TempRepo.CloneOf(outer);
        await kit.OpenAsync(clone);
        using var catalog = new SubmoduleCatalog(kit.Workspace, service);
        await catalog.RefreshAsync();
        SubmoduleActions actions = CreateActions(catalog);

        await actions.UpdateAsync(catalog.Current[0], true);

        Assert.Equal(SubmoduleState.UpToDate, catalog.Current[0].State);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text == $"Updated {Folder}.");
    }

    [Fact]
    public async Task Update_all_runs_without_a_path()
    {
        using TempRepo clone = TempRepo.CloneOf(outer);
        await kit.OpenAsync(clone);
        using var catalog = new SubmoduleCatalog(kit.Workspace, service);
        await catalog.RefreshAsync();

        await CreateActions(catalog).UpdateAsync(null, true);

        Assert.Equal(SubmoduleState.UpToDate, catalog.Current[0].State);
        Assert.Contains(kit.Toasts.Toasts, toast => toast.Text == "Updated the submodules.");
    }

    [Fact]
    public async Task The_palette_open_only_offers_initialized_submodules()
    {
        RepoContext repo = await kit.OpenAsync(outer);
        using var catalog = new SubmoduleCatalog(kit.Workspace, service);
        await catalog.RefreshAsync();

        await CreateActions(catalog).OpenPromptedAsync();

        Assert.Equal([catalog.Current[0].FullPathIn(repo)], windows.Focused);
    }

    [Fact]
    public async Task In_bisect_mode_the_menu_is_disabled_with_the_reason_and_the_palette_commands_are_not_bisect_safe()
    {
        RepoContext repo = await kit.OpenAsync(outer);
        using var catalog = new SubmoduleCatalog(kit.Workspace, service);
        await catalog.RefreshAsync();
        var gate = new AppModeGate();
        SubmoduleActions actions = CreateActions(catalog);
        var contributor = new SubmoduleShellMenuContributor(catalog, actions, gate);
        Assert.True(Assert.Single(contributor.GetItems(new MenuShellContext(repo))).IsEnabled);

        gate.SetMode(AppMode.Bisect);

        MenuItemModel submenu = Assert.Single(contributor.GetItems(new MenuShellContext(repo)));
        Assert.False(submenu.IsEnabled);
        Assert.Equal("Not available in bisect mode", submenu.DisabledReason);
        Assert.All(submenu.Children.Where(child => !child.IsSeparator), child => Assert.False(child.IsEnabled));
        Assert.All(submenu.Children.SelectMany(child => child.Children), child => Assert.Equal("Not available in bisect mode", child.DisabledReason));
        IReadOnlyList<PaletteCommand> commands = new SubmodulePaletteCommands(actions).GetCommands();
        Assert.All(commands, command => Assert.False(command.IsBisectSafe));
        Assert.All(commands, command => Assert.True(command.CheckAvailable()));
    }

    [Fact]
    public async Task A_repository_without_submodules_has_no_menu_entry_and_no_palette_commands()
    {
        using TempRepo plain = TempRepo.Init();
        plain.CommitFile("a.txt", "a\n", "a");
        RepoContext repo = await kit.OpenAsync(plain);
        using var catalog = new SubmoduleCatalog(kit.Workspace, service);
        await catalog.RefreshAsync();
        SubmoduleActions actions = CreateActions(catalog);

        Assert.Empty(new SubmoduleShellMenuContributor(catalog, actions, new AppModeGate()).GetItems(new MenuShellContext(repo)));
        Assert.All(new SubmodulePaletteCommands(actions).GetCommands(), command => Assert.False(command.CheckAvailable()));
    }
}
