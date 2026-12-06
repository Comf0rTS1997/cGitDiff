using CommunityToolkit.Mvvm.Input;
using cGitDiff.Conflict;
using cGitDiff.Core.Repo;
using cGitDiff.Palette;
using cGitDiff.Settings;
using cGitDiff.Tests.Shell;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Conflict;

public sealed class ConflictPaletteCommandsTests : IDisposable
{
    private readonly ConflictTestHost host = new();
    private readonly FakeRepoMonitor monitor = new();
    private readonly ConflictPageNavigator navigator;
    private readonly ConflictPaletteCommands palette;

    public ConflictPaletteCommandsTests()
    {
        navigator = new ConflictPageNavigator(() => host.OpenPageAsync(null));
        palette = new ConflictPaletteCommands(navigator, host.Workspace, monitor);
    }

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public void The_commands_are_declared_once_none_has_a_gesture_and_none_is_bisect_safe()
    {
        IReadOnlyList<PaletteCommand> commands = palette.GetCommands();

        Assert.Equal(
            [
                ConflictPaletteCommands.ResolveId,
                ConflictPaletteCommands.TakeOursId,
                ConflictPaletteCommands.TakeTheirsId,
                ConflictPaletteCommands.KeepId,
                ConflictPaletteCommands.DeleteId,
                ConflictPaletteCommands.MergeToolId,
                ConflictPaletteCommands.FindId,
            ],
            commands.Select(command => command.Id));
        Assert.Equal(commands.Count, commands.Select(command => command.Id).Distinct().Count());
        Assert.All(commands, command => Assert.Null(command.Gesture));
        Assert.All(commands, command => Assert.False(command.IsBisectSafe));
    }

    [Fact]
    public async Task The_actions_on_a_file_are_available_only_while_the_repository_has_conflicts()
    {
        host.MergeWithConflicts("a.txt");
        host.Workspace.Focus(await GitTestContext.Shared.OpenAsync(host.Repo.Path));
        PaletteCommand takeOurs = Command(ConflictPaletteCommands.TakeOursId);

        Assert.False(takeOurs.CheckAvailable());
        monitor.Set(ShellSnapshots.InProgress(RepoStateKind.Merge, 0, 0, "a.txt"));

        Assert.True(takeOurs.CheckAvailable());
        Assert.True(Command(ConflictPaletteCommands.ResolveId).CheckAvailable());
        Assert.True(Command(ConflictPaletteCommands.FindId).CheckAvailable());
    }

    [Theory]
    [InlineData(ConflictPaletteCommands.TakeOursId, "main\n")]
    [InlineData(ConflictPaletteCommands.TakeTheirsId, "side\n")]
    public async Task Take_ours_or_theirs_opens_the_conflict_page_and_takes_that_side_of_the_selected_file(string id, string expected)
    {
        host.MergeWithConflicts("a.txt");

        await RunAsync(id);

        Assert.Equal(WorkspacePageKeys.Conflict, Assert.Single(navigator.Visits).Key);
        Assert.Equal(expected, File.ReadAllText(Path.Combine(host.Repo.Path, "a.txt")));
        Assert.Empty(navigator.Page!.Files);
    }

    [Fact]
    public async Task Keep_and_delete_resolve_the_selected_file_one_side_deleted()
    {
        CreateDeleteModifyConflicts();

        await RunAsync(ConflictPaletteCommands.KeepId);
        await navigator.Page!.WhenLoadedAsync();
        await RunAsync(ConflictPaletteCommands.DeleteId);

        Assert.True(File.Exists(Path.Combine(host.Repo.Path, "a.txt")));
        Assert.False(File.Exists(Path.Combine(host.Repo.Path, "b.txt")));
        Assert.Empty(navigator.Page.Files);
        Assert.Equal("A  a.txt", host.Repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Keep_and_take_refuse_the_wrong_kind_of_conflict_instead_of_acting()
    {
        host.MergeWithConflicts("a.txt");
        await navigator.OpenAsync();

        await RunAsync(ConflictPaletteCommands.KeepId);
        await RunAsync(ConflictPaletteCommands.DeleteId);

        Assert.Contains("<<<<<<<", File.ReadAllText(Path.Combine(host.Repo.Path, "a.txt")));
        Assert.Single(navigator.Page!.Files);
        Assert.Equal(2, host.Toasts.Toasts.Count(toast => toast.Kind == ToastKind.Warning));
    }

    [Fact]
    public async Task Take_refuses_a_file_one_side_deleted_instead_of_failing_in_git()
    {
        CreateDeleteModifyConflicts();
        await navigator.OpenAsync();

        await RunAsync(ConflictPaletteCommands.TakeOursId);

        Assert.Equal(2, navigator.Page!.Files.Count);
        Assert.Contains(host.Toasts.Toasts, toast => toast.Kind == ToastKind.Warning);
        Assert.Empty(host.Dialogs.Errors);
    }

    [Fact]
    public async Task The_merge_tool_entry_runs_the_tool_named_in_the_settings()
    {
        host.Repo.Git("config", "merge.tool", "broken");
        host.Repo.Git("config", "mergetool.broken.cmd", "exit 1");
        host.Repo.Git("config", "mergetool.broken.trustExitCode", "true");
        host.Repo.Git("config", "mergetool.fake.cmd", "cp \"$REMOTE\" \"$MERGED\"");
        host.Repo.Git("config", "mergetool.fake.trustExitCode", "true");
        host.Repo.Git("config", "mergetool.keepBackup", "false");
        host.MergeWithConflicts("a.txt");
        host.Settings.Update<SettingsGit>(settings => settings with { ExternalMergeTool = "fake" });

        await RunAsync(ConflictPaletteCommands.MergeToolId);

        Assert.Equal("side\n", File.ReadAllText(Path.Combine(host.Repo.Path, "a.txt")));
        Assert.Empty(navigator.Page!.Files);
    }

    [Fact]
    public async Task Without_a_tool_in_the_settings_the_merge_tool_entry_leaves_the_choice_to_git()
    {
        host.Repo.Git("config", "merge.tool", "broken");
        host.Repo.Git("config", "mergetool.broken.cmd", "exit 1");
        host.Repo.Git("config", "mergetool.broken.trustExitCode", "true");
        host.MergeWithConflicts("a.txt");

        await RunAsync(ConflictPaletteCommands.MergeToolId);

        Assert.Single(host.Dialogs.Errors);
        Assert.Single(navigator.Page!.Files);
    }

    [Fact]
    public async Task Find_opens_the_page_and_asks_it_to_show_its_find_panel()
    {
        host.MergeWithConflicts("a.txt");
        ConflictViewModel page = await navigator.OpenAsync();
        int requests = 0;
        page.FindRequested += (_, _) => requests++;

        await RunAsync(ConflictPaletteCommands.FindId);

        Assert.Equal(1, requests);
        Assert.Empty(navigator.Visits);
    }

    [Fact]
    public async Task A_command_run_while_the_page_is_showing_does_not_navigate_again()
    {
        host.MergeWithConflicts("a.txt", "b.txt");
        await navigator.OpenAsync();

        await RunAsync(ConflictPaletteCommands.TakeOursId);

        Assert.Empty(navigator.Visits);
        Assert.Equal(["b.txt"], navigator.Page!.Files.Select(file => file.Path));
    }

    private PaletteCommand Command(string id)
    {
        return palette.GetCommands().Single(command => command.Id == id);
    }

    private Task RunAsync(string id)
    {
        return ((IAsyncRelayCommand)Command(id).Command).ExecuteAsync(null);
    }

    /// <summary>Both files changed on the side branch and deleted on main, so each is in a delete/modify conflict.</summary>
    private void CreateDeleteModifyConflicts()
    {
        host.Repo.CommitFile("a.txt", "base\n", "base a");
        host.Repo.CommitFile("b.txt", "base\n", "base b");
        host.Repo.CheckoutNew("side");
        host.Repo.CommitFile("a.txt", "changed a\n", "side changes a");
        host.Repo.CommitFile("b.txt", "changed b\n", "side changes b");
        host.Repo.Checkout("main");
        host.Repo.Git("rm", "-q", "a.txt", "b.txt");
        host.Repo.Commit("main deletes both");
        Assert.NotEqual(0, host.Repo.Merge("side", true).ExitCode);
    }
}
