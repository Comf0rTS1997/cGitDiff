using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Palette;
using cGitDiff.Workspace;

namespace cGitDiff.Shell;

/// <summary>The command bar: the Changes and History view selector, the search box in the middle, the sync buttons and the menu button at the right end.</summary>
public sealed partial class ShellCommandBarViewModel : ObservableObject, IDisposable
{
    private static readonly string ChangesToolTipText = PaletteShortcuts.ToolTip("Changes", PaletteShortcut.ShowChanges);

    private readonly IWorkspaceNavigator navigator;
    private readonly IWorkspace workspace;
    private readonly IShellRepoMonitor monitor;
    private readonly ShellRepositoryCommands repository;
    private readonly IPaletteLauncher palette;

    public ShellCommandBarViewModel(IWorkspaceNavigator navigator, IWorkspace workspace, IAppModeGate gate, IShellRepoMonitor monitor, ShellSyncViewModel sync, ShellRepositoryCommands repository, IPaletteLauncher palette)
    {
        this.navigator = navigator;
        this.workspace = workspace;
        this.monitor = monitor;
        this.repository = repository;
        this.palette = palette;
        Gate = gate;
        Sync = sync;
        navigator.PropertyChanged += OnNavigatorChanged;
        workspace.FocusChanged += OnFocusChanged;
        gate.ModeChanged += OnModeChanged;
        monitor.Changed += OnMonitorChanged;
    }

    /// <summary>Raised when the menu button is pressed; the shell opens the main menu.</summary>
    public event EventHandler? MenuRequested;

    public IAppModeGate Gate { get; }

    public ShellSyncViewModel Sync { get; }

    public bool IsChangesActive => navigator.CurrentKey?.Section == WorkspaceSection.Changes;

    public bool IsHistoryActive => navigator.CurrentKey?.Section == WorkspaceSection.History;

    /// <summary>Staged, unstaged and conflicted paths of the focused worktree.</summary>
    public int ChangesCount => monitor.Current.ChangeCount;

    public bool HasChangesCount => ChangesCount > 0;

    /// <summary>The count badge turns to a warning while files are in conflict.</summary>
    public bool HasConflicts => monitor.Current.HasConflicts;

    public bool HasRepository => workspace.Repo is not null;

    /// <summary>Without a repository the bar offers Open, Clone and Init instead of the views and the sync buttons.</summary>
    public bool ShowRepositoryActions => !HasRepository;

    /// <summary>The Changes view is off while bisecting, and the tooltip says why.</summary>
    public string? ChangesToolTip => Gate.IsNormal ? ChangesToolTipText : Gate.DisabledReason;

    private bool CanShowChanges => HasRepository && Gate.IsNormal;

    public void Dispose()
    {
        navigator.PropertyChanged -= OnNavigatorChanged;
        workspace.FocusChanged -= OnFocusChanged;
        Gate.ModeChanged -= OnModeChanged;
        monitor.Changed -= OnMonitorChanged;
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
    private Task InitRepositoryAsync()
    {
        return repository.InitAsync();
    }

    [RelayCommand]
    private void OpenMenu()
    {
        MenuRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Search()
    {
        palette.Open(PaletteMode.GoTo);
    }

    [RelayCommand(CanExecute = nameof(CanShowChanges))]
    private Task ShowChangesAsync()
    {
        return navigator.NavigateAsync(WorkspacePageKeys.Changes, null);
    }

    [RelayCommand(CanExecute = nameof(HasRepository))]
    private Task ShowHistoryAsync()
    {
        return navigator.NavigateAsync(WorkspacePageKeys.History, null);
    }

    private void OnNavigatorChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(IsChangesActive));
        OnPropertyChanged(nameof(IsHistoryActive));
    }

    private void OnFocusChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(HasRepository));
        OnPropertyChanged(nameof(ShowRepositoryActions));
        ShowChangesCommand.NotifyCanExecuteChanged();
        ShowHistoryCommand.NotifyCanExecuteChanged();
    }

    private void OnModeChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(ChangesToolTip));
        ShowChangesCommand.NotifyCanExecuteChanged();
    }

    private void OnMonitorChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(ChangesCount));
        OnPropertyChanged(nameof(HasChangesCount));
        OnPropertyChanged(nameof(HasConflicts));
    }
}
