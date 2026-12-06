using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Sync;
using cGitDiff.Palette;
using cGitDiff.Themes;
using Wpf.Ui.Controls;

namespace cGitDiff.Shell;

/// <summary>The palette commands and shortcuts of the shell itself: views, history, menu, repository, settings.</summary>
public sealed class ShellPaletteCommands : IPaletteCommandSource
{
    private const string ViewCategory = "View";
    private const string RepositoryCategory = "Repository";
    private const string AppCategory = "App";
    private const string SyncCategory = "Sync";

    private readonly ShellViewModel shell;
    private readonly ShellSyncViewModel sync;

    public ShellPaletteCommands(ShellViewModel shell)
    {
        this.shell = shell;
        sync = shell.CommandBar.Sync;
    }

    public IReadOnlyList<PaletteCommand> GetCommands()
    {
        return
        [
            new PaletteCommand("shell.showChanges", "Show Changes", ViewCategory, shell.CommandBar.ShowChangesCommand, false)
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.ShowChanges),
                Icon = SymbolRegular.DocumentEdit24,
            },
            new PaletteCommand("shell.showHistory", "Show History", ViewCategory, shell.CommandBar.ShowHistoryCommand, true)
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.ShowHistory),
                Icon = SymbolRegular.History24,
            },
            new PaletteCommand("shell.fetch", "Fetch all remotes", SyncCategory, sync.FetchCommand, false)
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.Fetch),
                Icon = SymbolRegular.ArrowSync24,
            },
            new PaletteCommand("shell.pull", "Pull", SyncCategory, sync.PullCommand, false)
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.Pull),
                Icon = SymbolRegular.ArrowDownload24,
            },
            PullCommand("shell.pullFfOnly", "Pull (fast-forward only)", SyncPullMode.FfOnly),
            PullCommand("shell.pullMerge", "Pull and merge", SyncPullMode.Merge),
            PullCommand("shell.pullRebase", "Pull and rebase", SyncPullMode.Rebase),
            new PaletteCommand("shell.push", "Push", SyncCategory, sync.PushCommand, false)
            {
                Gesture = PaletteShortcuts.Gesture(PaletteShortcut.Push),
                Icon = SymbolRegular.ArrowUpload24,
            },
            new PaletteCommand("shell.forcePush", "Force push (with lease)", SyncCategory, sync.ForcePushCommand, false) { Icon = SymbolRegular.Warning24 },
            new PaletteCommand("shell.pushTags", "Push all tags", SyncCategory, sync.PushTagsCommand, false) { Icon = SymbolRegular.Tag24 },
            new PaletteCommand("shell.back", "Go back", ViewCategory, shell.GoBackCommand, true) { Gesture = PaletteShortcuts.Gesture(PaletteShortcut.Back) },
            new PaletteCommand("shell.forward", "Go forward", ViewCategory, shell.GoForwardCommand, true) { Gesture = PaletteShortcuts.Gesture(PaletteShortcut.Forward) },
            new PaletteCommand("shell.refresh", "Refresh", ViewCategory, shell.RefreshCommand, true) { Gesture = PaletteShortcuts.Gesture(PaletteShortcut.Refresh) },
            new PaletteCommand("shell.gitLog", "Toggle git log", ViewCategory, shell.GitLog.ToggleCommand, true) { Gesture = PaletteShortcuts.Gesture(PaletteShortcut.GitLog) },
            new PaletteCommand("shell.menu", "Open menu", AppCategory, shell.OpenMainMenuCommand, true) { Gesture = PaletteShortcuts.Gesture(PaletteShortcut.Menu) },
            new PaletteCommand("shell.settings", "Settings", AppCategory, shell.OpenSettingsCommand, true) { Gesture = PaletteShortcuts.Gesture(PaletteShortcut.Settings) },
            new PaletteCommand("shell.about", "About cGitDiff", AppCategory, shell.OpenAboutCommand, true),
            new PaletteCommand("shell.openRepository", "Open repository", RepositoryCategory, shell.OpenRepositoryCommand, false) { Gesture = PaletteShortcuts.Gesture(PaletteShortcut.OpenRepository) },
            new PaletteCommand("shell.cloneRepository", "Clone repository", RepositoryCategory, shell.CloneRepositoryCommand, false) { Icon = SymbolRegular.CloudArrowDown24 },
            new PaletteCommand("shell.createRepository", "Create repository", RepositoryCategory, shell.CreateRepositoryCommand, false) { Icon = SymbolRegular.Add24 },
            new PaletteCommand("shell.closeRepository", "Close repository", RepositoryCategory, shell.CloseRepositoryCommand, false),
            ThemeCommand("shell.theme.system", "Theme: use system setting", ThemePreference.System),
            ThemeCommand("shell.theme.light", "Theme: light", ThemePreference.Light),
            ThemeCommand("shell.theme.dark", "Theme: dark", ThemePreference.Dark),
        ];
    }

    private PaletteCommand PullCommand(string id, string title, SyncPullMode mode)
    {
        return new PaletteCommand(id, title, SyncCategory, new RelayCommand(() => sync.PullWithModeCommand.Execute(mode), () => sync.CanPull), false);
    }

    private PaletteCommand ThemeCommand(string id, string title, ThemePreference preference)
    {
        return new PaletteCommand(id, title, AppCategory, new RelayCommand(() => shell.SetThemeCommand.Execute(preference)), true);
    }
}
