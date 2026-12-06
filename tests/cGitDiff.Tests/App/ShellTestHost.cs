using System.Windows;
using cGitDiff.AppModes;
using cGitDiff.Branch;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Palette;
using cGitDiff.Safety;
using cGitDiff.Tests.Shell;
using cGitDiff.Tests.Themes;
using cGitDiff.Platform;
using cGitDiff.Shell;
using cGitDiff.Stash;
using cGitDiff.Themes;
using cGitDiff.Windowing;
using cGitDiff.Workspace;
using cGitDiff.Worktree;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.App;

public sealed class FakeThemeService : IThemeService
{
    public event EventHandler? ThemeChanged
    {
        add
        {
        }

        remove
        {
        }
    }

    public ThemePreference Preference { get; private set; } = ThemePreference.System;

    public ThemeKind Current => ThemeKind.Light;

    public void Start()
    {
    }

    public void SetPreference(ThemePreference preference) => Preference = preference;
}

public sealed class FakeFileDialogs : IPlatformFileDialogService
{
    public string? Folder { get; set; }

    public string? File { get; set; }

    public string? PickFolder(string title) => Folder;

    public string? PickFileToOpen(string title, string filter) => File;

    public string? PickFileToSave(string title, string suggestedName, string filter) => null;
}

public sealed class FakeWindowService : IWindowingService
{
    public List<string> FocusedPaths { get; } = [];

    public int SettingsShown { get; private set; }

    public int AboutShown { get; private set; }

    public Task<bool> OpenShellAsync(string path) => Task.FromResult(true);

    public Task<bool> FocusWorktreeAsync(IWorkspace requester, string path)
    {
        FocusedPaths.Add(path);
        return Task.FromResult(true);
    }

    public void ShowShellOrActivate()
    {
    }

    public void ShowSettings() => SettingsShown++;

    public void ShowAbout() => AboutShown++;

    public bool TryActivate(string key) => false;

    public TWindow OpenOrActivate<TWindow>(string key)
        where TWindow : Window
    {
        throw new NotSupportedException();
    }

    public TWindow OpenOrActivate<TWindow>(string key, Action<TWindow, IServiceProvider> initialize)
        where TWindow : Window
    {
        throw new NotSupportedException();
    }
}

public sealed class FakeStateBarSource : IShellStateBarSource
{
    private IReadOnlyList<ShellStateBarEntry> entries = [];

    public event EventHandler? Changed;

    public IReadOnlyList<ShellStateBarEntry> Entries
    {
        get => entries;
        set
        {
            entries = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}

public sealed class FakeShellMenuContributor : IMenuShellContributor
{
    public List<MenuShellContext> Contexts { get; } = [];

    public IReadOnlyList<cGitDiff.Menus.MenuItemModel> GetItems(MenuShellContext context)
    {
        Contexts.Add(context);
        return [new cGitDiff.Menus.MenuItemModel { Header = "Repository settings...", Group = "Contrib", Order = 1 }];
    }
}

/// <summary>A shell view model with its real slots, over fakes of everything that touches the machine.</summary>
public sealed class ShellTestHost : IDisposable
{
    private readonly string folder = TempDirectory.Create("shell");
    private readonly SettingsHolder settings;

    public ShellTestHost()
    {
        settings = new SettingsHolder(folder);
        Motion = new MotionService(settings.Store, new MotionFakeSystemSetting(true));
        Gate = new AppModeGate();
        var dispatcher = new FakeUiDispatcher();
        Toasts = new FakeToastService();
        var navigatorServices = new ServiceCollection().AddSingleton(Pages).BuildServiceProvider();
        WorkspacePageRegistration[] registrations =
        [
            new(WorkspacePageKeys.Welcome, typeof(FakePage)),
            new(WorkspacePageKeys.Changes, typeof(FakePage)),
            new(WorkspacePageKeys.History, typeof(FakePage)),
        ];
        Navigator = new WorkspaceNavigator(navigatorServices, registrations, Workspace, new WorkspaceViewState(settings.Store), Toasts);
        var runner = new OperationRunner(Workspace, Dialogs, Toasts, new FakeAutostash(), dispatcher);
        var safety = new SafetyGuard(settings.Store, Dialogs);
        Sync = new ShellSyncViewModel(Monitor, SyncService, runner, safety, Toasts, settings.Store, Workspace, Gate);
        var repositoryCommands = new ShellRepositoryCommands(Workspace, Windows, Files, Dialogs, runner, GitClient, new RepoLocator(GitClient), Toasts);
        CommandBar = new ShellCommandBarViewModel(Navigator, Workspace, Gate, Monitor, Sync, repositoryCommands, Launcher);
        StateBar = new ShellStateBarViewModel([StateSource], dispatcher);
        var log = new cGitDiff.Core.Git.GitCommandLog();
        GitLog = new ShellGitLogViewModel(log, dispatcher, GitClient, Workspace, Clipboard, Toasts, safety, Monitor, Gate);
        Log = log;
        var pickers = cGitDiff.Tests.Pickers.PickerTestFactory.Create(Workspace, Gate, Toasts, runner, settings.Store);
        StatusBar = new ShellStatusBarViewModel(pickers.Branch, pickers.Worktree, pickers.Stash, runner, GitLog, Gate, Workspace, [Strip], Monitor, Navigator, Time);
        var autoFetch = new ShellAutoFetch(settings.Store, Workspace, Gate, Monitor, runner, SyncService, dispatcher, Time, Toasts);
        Shell = new ShellViewModel(Workspace, Navigator, Gate, Theme, Windows, settings.Store, repositoryCommands, autoFetch, CommandBar, StateBar, StatusBar, [MenuContributor]);
    }

    public PageLog Pages { get; } = new();

    public FakeWorkspace Workspace { get; } = new();

    public FakeDialogService Dialogs { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public FakeRepoMonitor Monitor { get; } = new();

    public FakeSyncService SyncService { get; } = new();

    public FakeGitClient GitClient { get; } = new();

    public PaletteLauncher Launcher { get; } = new();

    public ManualTimeProvider Time { get; } = new();

    public ShellSyncViewModel Sync { get; }

    public AppModeGate Gate { get; }

    public FakeToastService Toasts { get; }

    public WorkspaceNavigator Navigator { get; }

    public FakeThemeService Theme { get; } = new();

    public MotionService Motion { get; }

    public FakeWindowService Windows { get; } = new();

    public FakeFileDialogs Files { get; } = new();

    public FakeStateBarSource StateSource { get; } = new();

    public FakeModeStrip Strip { get; } = new();

    public FakeShellMenuContributor MenuContributor { get; } = new();

    public ShellCommandBarViewModel CommandBar { get; }

    public ShellStateBarViewModel StateBar { get; }

    public ShellGitLogViewModel GitLog { get; }

    public cGitDiff.Core.Git.GitCommandLog Log { get; }

    public ShellStatusBarViewModel StatusBar { get; }

    public ShellViewModel Shell { get; }

    public SettingsHolder Settings => settings;

    public void Dispose()
    {
        Motion.Dispose();
        Shell.Dispose();
        Navigator.Dispose();
        settings.Dispose();
        TempDirectory.Delete(folder);
    }
}