using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Settings;
using cGitDiff.Themes;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.Shell;

/// <summary>The view model of one shell window: its title and menu, with the command bar, state bar, status bar, page host and git log as slots.</summary>
public sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    private readonly IWorkspace workspace;
    private readonly IWorkspaceNavigator navigator;
    private readonly IThemeService theme;
    private readonly IWindowingService windows;
    private readonly ShellRepositoryCommands repository;
    private readonly ShellAutoFetch autoFetch;
    private readonly ISettingsStore settings;
    private readonly IReadOnlyList<IMenuShellContributor> menuContributors;

    public ShellViewModel(
        IWorkspace workspace,
        IWorkspaceNavigator navigator,
        IAppModeGate gate,
        IThemeService theme,
        IWindowingService windows,
        ISettingsStore settings,
        ShellRepositoryCommands repository,
        ShellAutoFetch autoFetch,
        ShellCommandBarViewModel commandBar,
        ShellStateBarViewModel stateBar,
        ShellStatusBarViewModel statusBar,
        IEnumerable<IMenuShellContributor> menuContributors)
    {
        this.workspace = workspace;
        this.navigator = navigator;
        this.theme = theme;
        this.windows = windows;
        this.repository = repository;
        this.autoFetch = autoFetch;
        this.settings = settings;
        this.menuContributors = menuContributors.ToList();
        Gate = gate;
        CommandBar = commandBar;
        commandBar.MenuRequested += OnCommandBarMenuRequested;
        StateBar = stateBar;
        StatusBar = statusBar;
        workspace.FocusChanged += OnFocusChanged;
        gate.PropertyChanged += OnGateChanged;
        navigator.PropertyChanged += OnNavigatorChanged;
        autoFetch.Start();
    }

    /// <summary>Raised when the main menu should open, from the command bar button or its shortcut.</summary>
    public event EventHandler? MainMenuRequested;

    public IAppModeGate Gate { get; }

    public IWorkspaceNavigator Navigator => navigator;

    public ShellCommandBarViewModel CommandBar { get; }

    public ShellStateBarViewModel StateBar { get; }

    public ShellStatusBarViewModel StatusBar { get; }

    public ShellGitLogViewModel GitLog => StatusBar.GitLog;

    public string Title => ShellTitle.Format(workspace.Repo, Gate.Mode);

    public string? TitleToolTip => workspace.Repo?.WorktreeRoot;

    public bool CanGoBack => navigator.CanGoBack;

    public bool CanGoForward => navigator.CanGoForward;

    /// <summary>Shows the page the focused worktree was on, or the welcome page; call once after the window was made.</summary>
    public Task StartAsync()
    {
        return navigator.RestoreAsync();
    }

    public IReadOnlyList<MenuItemModel> BuildMainMenu()
    {
        var context = new MenuShellContext(workspace.Repo);
        var contributions = menuContributors.SelectMany(contributor => contributor.GetItems(context)).ToList();
        var input = new ShellMainMenuInput(
            workspace.Repo,
            settings.Get<ShellSettings>().RecentRepositories,
            theme.Preference,
            Gate.IsNormal,
            Gate.DisabledReason,
            OpenRepositoryCommand,
            OpenRecentCommand,
            CloneRepositoryCommand,
            CreateRepositoryCommand,
            CloseRepositoryCommand,
            SetThemeCommand,
            OpenSettingsCommand,
            OpenAboutCommand,
            contributions);
        return ShellMainMenu.Build(input);
    }

    public void Dispose()
    {
        CommandBar.MenuRequested -= OnCommandBarMenuRequested;
        workspace.FocusChanged -= OnFocusChanged;
        Gate.PropertyChanged -= OnGateChanged;
        navigator.PropertyChanged -= OnNavigatorChanged;
    }

    /// <summary>Opens a folder dropped on the window, or the folder of a dropped file.</summary>
    public Task OpenDroppedAsync(string path)
    {
        return repository.OpenDroppedAsync(path, Gate);
    }

    [RelayCommand]
    private void OpenMainMenu()
    {
        MainMenuRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private Task OpenRepositoryAsync()
    {
        return repository.PickAndOpenAsync();
    }

    [RelayCommand]
    private Task CloneRepositoryAsync()
    {
        return repository.CloneAsync();
    }

    [RelayCommand]
    private Task CreateRepositoryAsync()
    {
        return repository.InitAsync();
    }

    [RelayCommand]
    private async Task OpenRecentAsync(string? path)
    {
        if (!string.IsNullOrEmpty(path))
        {
            await windows.FocusWorktreeAsync(workspace, path);
        }
    }

    [RelayCommand]
    private void CloseRepository()
    {
        workspace.Close();
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private Task GoBackAsync()
    {
        return navigator.GoBackAsync();
    }

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private Task GoForwardAsync()
    {
        return navigator.GoForwardAsync();
    }

    [RelayCommand]
    private void Refresh()
    {
        workspace.RequestRefresh(RepoChangeFlags.All);
    }

    [RelayCommand]
    private void OpenSettings()
    {
        windows.ShowSettings();
    }

    [RelayCommand]
    private void OpenAbout()
    {
        windows.ShowAbout();
    }

    [RelayCommand]
    private void SetTheme(ThemePreference preference)
    {
        theme.SetPreference(preference);
    }

    private void OnCommandBarMenuRequested(object? sender, EventArgs e)
    {
        OpenMainMenu();
    }

    private void OnFocusChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(TitleToolTip));
    }

    private void OnGateChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(Title));
    }

    private void OnNavigatorChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        GoBackCommand.NotifyCanExecuteChanged();
        GoForwardCommand.NotifyCanExecuteChanged();
    }
}
