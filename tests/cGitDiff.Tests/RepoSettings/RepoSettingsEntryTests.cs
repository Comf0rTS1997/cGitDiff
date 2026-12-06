using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.RepoSettings;
using cGitDiff.Tests.Pickers;
using cGitDiff.Windowing;

namespace cGitDiff.Tests.RepoSettings;

public sealed class RepoSettingsEntryTests : IDisposable
{
    private readonly RepoSettingsTestKit kit = new();

    public void Dispose()
    {
        kit.Dispose();
    }

    [Fact]
    public void The_menu_entry_shows_with_a_repository_and_hides_without_one()
    {
        var contributor = new RepoSettingsShellMenuContributor(new RepoSettingsLauncher(kit.Workspace, new FakePickerWindows()), new AppModeGate());

        Assert.Empty(contributor.GetItems(new MenuShellContext(null)));
        Assert.Equal("Repository settings…", Assert.Single(contributor.GetItems(new MenuShellContext(FakeRepo()))).Header);
    }

    [Fact]
    public void In_bisect_mode_the_menu_entry_is_disabled_with_the_reason_and_the_palette_commands_are_not_bisect_safe()
    {
        var gate = new AppModeGate();
        var launcher = new RepoSettingsLauncher(kit.Workspace, new FakePickerWindows());
        var contributor = new RepoSettingsShellMenuContributor(launcher, gate);
        Assert.True(Assert.Single(contributor.GetItems(new MenuShellContext(FakeRepo()))).IsEnabled);
        gate.SetMode(AppMode.Bisect);

        MenuItemModel item = Assert.Single(contributor.GetItems(new MenuShellContext(FakeRepo())));
        Assert.False(item.IsEnabled);
        Assert.Equal("Not available in bisect mode", item.DisabledReason);
        IReadOnlyList<PaletteCommand> commands = new RepoSettingsPaletteCommands(launcher, kit.RemoteActions, Upstream()).GetCommands();
        Assert.Equal(
            [RepoSettingsPaletteCommands.OpenId, RepoSettingsPaletteCommands.AddRemoteId, RepoSettingsPaletteCommands.SetUpstreamId, RepoSettingsPaletteCommands.UnsetUpstreamId],
            commands.Select(command => command.Id));
        Assert.All(commands, command => Assert.False(command.IsBisectSafe));
    }

    [Fact]
    public void The_palette_commands_are_available_only_while_a_repository_is_open()
    {
        var launcher = new RepoSettingsLauncher(kit.Workspace, new FakePickerWindows());
        IReadOnlyList<PaletteCommand> commands = new RepoSettingsPaletteCommands(launcher, kit.RemoteActions, Upstream()).GetCommands();
        Assert.All(commands, command => Assert.False(command.CheckAvailable()));

        kit.Workspace.Focus(FakeRepo());

        Assert.All(commands, command => Assert.True(command.CheckAvailable()));
    }

    [Fact]
    public void The_window_key_is_per_repository_so_asking_again_brings_it_forward()
    {
        RepoContext first = FakeRepo();
        RepoContext sameRepoOtherWorktree = first with { WorktreeRoot = first.WorktreeRoot + "-wt", GitDir = first.GitDir + "-wt", DisplayName = "wt" };

        Assert.Equal(WindowingKeys.RepoSettingsFor(first.CommonDir), WindowingKeys.RepoSettingsFor(sameRepoOtherWorktree.CommonDir));
    }

    [Fact]
    public async Task The_root_view_model_loads_the_first_section_and_then_each_section_the_user_picks()
    {
        using TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "one\n", "first");
        RepoContext context = await kit.OpenAsync(repo);
        var branches = new RepoSettingsBranchesViewModel(kit.Refs, kit.Branches, kit.Runner, kit.Toasts, kit.DefaultBranch, kit.Gate);
        var remotes = new RepoSettingsRemotesViewModel(kit.Remotes, kit.RemoteActions, kit.Gate);
        var identity = new RepoSettingsIdentityViewModel(kit.Config, kit.Runner, kit.Toasts, kit.Gate);
        var lfs = new RepoSettingsLfsViewModel(new Lfs.FakeLfsService(), new cGitDiff.Lfs.LfsActions(kit.Workspace, new Lfs.FakeLfsService(), kit.Runner, kit.Dialogs, kit.Toasts), kit.Gate);
        using var root = new RepoSettingsViewModel(branches, remotes, identity, lfs, kit.Gate);

        await root.StartCommand.ExecuteAsync(context);
        await root.LoadSelectedCommand.ExecutionTask!;

        Assert.Equal(["Branches & upstream", "Remotes", "Identity", "Git LFS"], root.Sections.Select(section => section.Title));
        Assert.Same(branches, root.SelectedSection);
        Assert.StartsWith("Repository settings", root.Title);
        Assert.Contains(context.DisplayName, root.Title);
        Assert.Single(branches.Rows);

        root.SelectedSection = identity;
        await root.LoadSelectedCommand.ExecutionTask!;

        Assert.Contains("global identity", identity.GlobalNote);
    }

    private RepoSettingsUpstreamActions Upstream()
    {
        return new RepoSettingsUpstreamActions(kit.Workspace, kit.Refs, kit.Branches, kit.Runner, kit.Dialogs, kit.Toasts);
    }

    private static RepoContext FakeRepo()
    {
        return cGitDiff.Tests.App.FakeWorkspace.MakeRepo("settingsrepo");
    }
}
