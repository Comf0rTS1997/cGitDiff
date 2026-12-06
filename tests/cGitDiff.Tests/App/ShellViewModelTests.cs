using System.Windows.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Palette;
using cGitDiff.Shell;
using cGitDiff.Themes;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.App;

public sealed class ShellViewModelTests : IDisposable
{
    private readonly ShellTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public void TheTitle_FollowsTheFocusAndTheMode()
    {
        var changes = new List<string?>();
        host.Shell.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        Assert.Equal("cGitDiff", host.Shell.Title);
        Assert.Null(host.Shell.TitleToolTip);

        var repo = FakeWorkspace.MakeRepo("app");
        host.Workspace.Focus(repo);

        Assert.Equal("app — cGitDiff", host.Shell.Title);
        Assert.Equal(repo.WorktreeRoot, host.Shell.TitleToolTip);

        host.Gate.SetMode(AppMode.Bisect);

        Assert.Equal("app — Bisect Mode", host.Shell.Title);
        Assert.Contains(nameof(ShellViewModel.Title), changes);
    }

    [Fact]
    public async Task Start_ShowsWelcome_UntilARepositoryIsFocused()
    {
        await host.Shell.StartAsync();

        Assert.Equal(WorkspacePageKeys.Welcome, host.Navigator.CurrentKey);
    }

    [Fact]
    public void TheMainMenu_HasRepositorySection_Contributions_ThemeSettingsAndAbout_InOrder()
    {
        host.Workspace.Focus(FakeWorkspace.MakeRepo("app"));

        var menu = host.Shell.BuildMainMenu();

        var headers = menu.Select(item => item.Header).ToList();
        Assert.Equal(
            ["Repository", "Open repository…", "Clone…", "Create repository…", "Repository settings...", "Close repository", string.Empty, "Theme", "Use system setting", "Light", "Dark", string.Empty, "Settings", string.Empty, "About cGitDiff"],
            headers);
        Assert.Equal(host.Workspace.Repo, Assert.Single(host.MenuContributor.Contexts).Repo);
        Assert.Equal("Ctrl+O", menu.Single(item => item.Header == "Open repository…").ShortcutText);
        Assert.Equal("Ctrl+,", menu.Single(item => item.Header == "Settings").ShortcutText);
        Assert.All(menu.Where(item => item.Header is "Repository" or "Theme"), item => Assert.True(item.IsHeading));
    }

    [Fact]
    public void TheMainMenu_ListsRecentRepositories_WithTheCurrentOneChecked()
    {
        var current = FakeWorkspace.MakeRepo("current");
        host.Settings.Store.Update<ShellSettings>(settings => settings.WithRecent(@"C:\old", DateTimeOffset.UnixEpoch).WithRecent(current.WorktreeRoot, DateTimeOffset.UnixEpoch));
        host.Workspace.Focus(current);

        var menu = host.Shell.BuildMainMenu();

        Assert.Equal([current.DisplayName, "old"], menu.Skip(1).Take(2).Select(item => item.Header));
        Assert.Equal([current.WorktreeRoot, @"C:\old"], menu.Skip(1).Take(2).Select(item => item.SecondaryText));
        Assert.True(menu[1].IsChecked);
        Assert.False(menu[2].IsChecked);
        Assert.Equal(@"C:\old", menu[2].CommandParameter);
    }

    [Fact]
    public void TheThemeSection_IsInlineUnderItsHeading_WithIcons_AndTheCurrentPreferenceChecked()
    {
        host.Theme.SetPreference(ThemePreference.Dark);

        var menu = host.Shell.BuildMainMenu();

        var heading = menu.Single(item => item.Header == "Theme");
        var choices = menu.Where(item => item.RadioGroup == "Theme").ToList();
        Assert.True(heading.IsHeading);
        Assert.Empty(heading.Children);
        Assert.Equal(["Use system setting", "Light", "Dark"], choices.Select(item => item.Header));
        Assert.Equal([false, false, true], choices.Select(item => item.IsChecked));
        Assert.All(choices, item => Assert.NotNull(item.Icon));
        Assert.True(menu.ToList().IndexOf(heading) < menu.ToList().IndexOf(choices[0]));
    }

    [Fact]
    public void InBisectMode_TheRepositoryEntriesAreDisabledWithTheReason_ButSettingsAndAboutStayOn()
    {
        host.Workspace.Focus(FakeWorkspace.MakeRepo("app"));
        host.Gate.SetMode(AppMode.Bisect);

        var menu = host.Shell.BuildMainMenu();

        var open = menu.Single(item => item.Header == "Open repository…");
        Assert.False(open.IsEnabled);
        Assert.Equal("Not available in bisect mode", open.DisabledReason);
        Assert.False(menu.Single(item => item.Header == "Close repository").IsEnabled);
        Assert.False(menu.Single(item => item.Header == "Repository settings...").IsEnabled);
        Assert.True(menu.Single(item => item.Header == "Settings").IsEnabled);
        Assert.True(menu.Single(item => item.Header == "About cGitDiff").IsEnabled);
    }

    [Fact]
    public void CloseRepository_IsDisabledWithoutARepository()
    {
        var close = host.Shell.BuildMainMenu().Single(item => item.Header == "Close repository");

        Assert.False(close.IsEnabled);
    }

    [Fact]
    public async Task OpeningARecentRepository_UsesTheWindowService()
    {
        await host.Shell.OpenRecentCommand.ExecuteAsync(@"C:\old");

        Assert.Equal([@"C:\old"], host.Windows.FocusedPaths);
    }

    [Fact]
    public void ThemeSettingsAndAboutCommands_ReachTheirServices()
    {
        host.Shell.SetThemeCommand.Execute(ThemePreference.Light);
        host.Shell.OpenSettingsCommand.Execute(null);
        host.Shell.OpenAboutCommand.Execute(null);

        Assert.Equal(ThemePreference.Light, host.Theme.Preference);
        Assert.Equal(1, host.Windows.SettingsShown);
        Assert.Equal(1, host.Windows.AboutShown);
    }

    [Fact]
    public void RefreshAndCloseRepository_GoThroughTheWorkspace()
    {
        host.Workspace.Focus(FakeWorkspace.MakeRepo("app"));

        host.Shell.RefreshCommand.Execute(null);
        host.Shell.CloseRepositoryCommand.Execute(null);

        Assert.Equal([RepoChangeFlags.All], host.Workspace.Refreshes);
        Assert.Null(host.Workspace.Repo);
    }

    [Fact]
    public void TheMainMenuRequest_RaisesTheEventTheWindowListensTo()
    {
        var raised = 0;
        host.Shell.MainMenuRequested += (_, _) => raised++;

        host.Shell.OpenMainMenuCommand.Execute(null);

        Assert.Equal(1, raised);
    }

    [Fact]
    public void TheMenuButtonOfTheCommandBar_OpensTheMainMenu()
    {
        var raised = 0;
        host.Shell.MainMenuRequested += (_, _) => raised++;

        host.CommandBar.OpenMenuCommand.Execute(null);

        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task CommandBar_ChangesNeedARepository_AndAreOffInBisectWithTheReasonAsTooltip()
    {
        Assert.False(host.CommandBar.ShowChangesCommand.CanExecute(null));
        Assert.False(host.CommandBar.ShowHistoryCommand.CanExecute(null));

        host.Workspace.Focus(FakeWorkspace.MakeRepo("app"));
        Assert.True(host.CommandBar.ShowChangesCommand.CanExecute(null));
        Assert.True(host.CommandBar.ShowHistoryCommand.CanExecute(null));
        Assert.Equal("Changes (Ctrl+1)", host.CommandBar.ChangesToolTip);

        host.Gate.SetMode(AppMode.Bisect);
        Assert.False(host.CommandBar.ShowChangesCommand.CanExecute(null));
        Assert.True(host.CommandBar.ShowHistoryCommand.CanExecute(null));
        Assert.Equal("Not available in bisect mode", host.CommandBar.ChangesToolTip);
        await host.CommandBar.ShowHistoryCommand.ExecuteAsync(null);
        Assert.Equal(WorkspacePageKeys.History, host.Navigator.CurrentKey);
    }

    [Fact]
    public async Task CommandBar_TheActiveViewFollowsThePageSection()
    {
        host.Workspace.Focus(FakeWorkspace.MakeRepo("app"));
        await host.Navigator.RestoreAsync();

        Assert.True(host.CommandBar.IsChangesActive);
        Assert.False(host.CommandBar.IsHistoryActive);

        await host.CommandBar.ShowHistoryCommand.ExecuteAsync(null);

        Assert.False(host.CommandBar.IsChangesActive);
        Assert.True(host.CommandBar.IsHistoryActive);
    }

    [Fact]
    public async Task BackAndForward_FollowTheNavigator()
    {
        host.Workspace.Focus(FakeWorkspace.MakeRepo("app"));
        await host.Navigator.RestoreAsync();
        Assert.False(host.Shell.GoBackCommand.CanExecute(null));

        await host.Navigator.NavigateAsync(WorkspacePageKeys.History, null);
        Assert.True(host.Shell.GoBackCommand.CanExecute(null));

        await host.Shell.GoBackCommand.ExecuteAsync(null);
        Assert.Equal(WorkspacePageKeys.Changes, host.Navigator.CurrentKey);
        Assert.True(host.Shell.GoForwardCommand.CanExecute(null));
    }

    [Fact]
    public void TheStatusBar_SwapsToTheActiveModeStrip_AndBack()
    {
        Assert.False(host.StatusBar.HasModeStrip);
        Assert.Null(host.StatusBar.ModeStripContent);

        host.Strip.IsActive = true;
        Assert.True(host.StatusBar.HasModeStrip);
        Assert.Equal("strip", host.StatusBar.ModeStripContent);

        host.Strip.IsActive = false;
        Assert.False(host.StatusBar.HasModeStrip);
    }

    [Fact]
    public void TheCommandBarSearch_OpensThePaletteOnGoTo()
    {
        var requested = new List<PaletteMode>();
        host.Launcher.OpenRequested += (_, mode) => requested.Add(mode);

        host.CommandBar.SearchCommand.Execute(null);

        Assert.Equal([PaletteMode.GoTo], requested);
    }

    [Fact]
    public void TheStateBar_ListsEverySourcesEntries_InOrder_AndFollowsChanges()
    {
        Assert.False(host.StateBar.HasEntries);

        host.StateSource.Entries =
        [
            new ShellStateBarEntry("late", ShellStateBarSeverity.Warning, "Later", []) { Order = 20 },
            new ShellStateBarEntry("early", ShellStateBarSeverity.Informational, "Earlier", []) { Order = 10 },
        ];

        Assert.True(host.StateBar.HasEntries);
        Assert.Equal(["early", "late"], host.StateBar.Entries.Select(entry => entry.Id));

        host.StateSource.Entries = [];
        Assert.False(host.StateBar.HasEntries);
    }

    [Fact]
    public void TheGitLog_CountsFailures_AndClearsThemWhenOpened()
    {
        host.Log.Add(Entry(GitRunState.Failed));
        host.Log.Add(Entry(GitRunState.Succeeded));

        Assert.Equal(1, host.GitLog.FailedCount);
        Assert.True(host.GitLog.HasFailures);

        host.GitLog.ToggleCommand.Execute(null);

        Assert.True(host.GitLog.IsOpen);
        Assert.Equal(0, host.GitLog.FailedCount);
    }

    private static GitCommandLogEntry Entry(GitRunState state)
    {
        return new GitCommandLogEntry(0, DateTimeOffset.UnixEpoch, ".", ["status"], GitAccess.Read, state == GitRunState.Failed ? 1 : 0, TimeSpan.Zero, string.Empty, false, string.Empty, state);
    }

    [Fact]
    public void ShellPaletteCommands_DeclareDistinctGestures_ForTheShellShortcuts()
    {
        var commands = new ShellPaletteCommands(host.Shell).GetCommands();

        var registry = new cGitDiff.Palette.PaletteCommandRegistry([new ShellPaletteCommands(host.Shell)]);

        Assert.Equal(commands.Count, registry.Commands.Count);
        var gestures = commands.Where(command => command.Gesture is not null).Select(command => (command.Gesture!.Key, command.Gesture.Modifiers)).ToList();
        Assert.Contains((Key.D1, ModifierKeys.Control), gestures);
        Assert.Contains((Key.D2, ModifierKeys.Control), gestures);
        Assert.Contains((Key.O, ModifierKeys.Control), gestures);
        Assert.Contains((Key.F5, ModifierKeys.None), gestures);
        Assert.Contains((Key.OemTilde, ModifierKeys.Control), gestures);
        Assert.Contains((Key.Left, ModifierKeys.Alt), gestures);
    }

    [Fact]
    public void AGatedShortcutCommand_IsInertInBisect_UnlessItIsBisectSafe()
    {
        var inner = new CountingCommand();
        var unsafeCommand = new ShellGatedCommand(inner, host.Gate, false, false);
        var safeCommand = new ShellGatedCommand(inner, host.Gate, true, false);

        unsafeCommand.Execute(null);
        host.Gate.SetMode(AppMode.Bisect);
        unsafeCommand.Execute(null);
        safeCommand.Execute(null);

        Assert.Equal(2, inner.Executions);
        Assert.False(unsafeCommand.CanExecute(null));
        Assert.True(safeCommand.CanExecute(null));
    }
}