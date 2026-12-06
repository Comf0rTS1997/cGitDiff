using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Menus;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Picker;

/// <summary>The shared behaviour of the three status bar pickers: open, filter, select, activate, menu and refresh.</summary>
public abstract partial class PickerViewModel : ObservableObject, IDisposable
{
    private const string NoRepositoryReason = "Open a repository first.";
    private const string NoMatchFormat = "Nothing matches “{0}”";

    private readonly PickerCoordinator coordinator;
    private readonly IToastService toasts;
    private IReadOnlyList<PickerRow> rows = [];
    private CancellationTokenSource? reloadSource;
    private string normalToolTip = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyMessage))]
    private string filter = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyPropertyChangedFor(nameof(EmptyMessage))]
    private IReadOnlyList<PickerItem> items = [];

    [ObservableProperty]
    private PickerItem? selectedItem;

    [ObservableProperty]
    private bool isOpen;

    protected PickerViewModel(PickerCoordinator coordinator, IWorkspace workspace, IAppModeGate gate, IToastService toasts)
    {
        this.coordinator = coordinator;
        this.toasts = toasts;
        Workspace = workspace;
        Gate = gate;
        workspace.FocusChanged += OnFocusChanged;
        workspace.RepositoryChanged += OnRepositoryChanged;
        gate.ModeChanged += OnModeChanged;
    }

    public IAppModeGate Gate { get; }

    public abstract string Title { get; }

    public abstract string FilterPlaceholder { get; }

    /// <summary>Whether the flyout shows a plus button next to the filter box.</summary>
    public virtual bool HasAdd => true;

    public virtual string AddToolTip => string.Empty;

    protected abstract string EmptyText { get; }

    public IReadOnlyList<PickerTab> Tabs { get; protected init; } = [];

    public bool HasTabs => Tabs.Count > 0;

    public bool IsEmpty => Items.Count == 0;

    public string EmptyMessage => Filter.Trim().Length > 0 ? string.Format(NoMatchFormat, Filter.Trim()) : EmptyText;

    /// <summary>True when a repository is focused and the app is not in a mode that disables the pickers.</summary>
    public bool IsAvailable => Workspace.Repo is not null && Gate.IsNormal;

    public string? UnavailableReason => Workspace.Repo is null ? NoRepositoryReason : Gate.DisabledReason;

    /// <summary>The status bar button's tooltip: its own text, or why it is disabled.</summary>
    public string ButtonToolTip => IsAvailable || UnavailableReason is null ? normalToolTip : UnavailableReason;

    protected IWorkspace Workspace { get; }

    /// <summary>What the button's tooltip says while the picker is available.</summary>
    protected string NormalToolTip
    {
        get => normalToolTip;
        set
        {
            normalToolTip = value;
            OnPropertyChanged(nameof(ButtonToolTip));
        }
    }

    /// <summary>The kinds of change that make the picker re-read its data.</summary>
    protected virtual RepoChangeFlags ReloadOn => RepoChangeFlags.Refs;

    public void Close()
    {
        IsOpen = false;
    }

    public IReadOnlyList<MenuItemModel> BuildMenuFor(PickerItem item)
    {
        return PickerMenuCloser.CloseFirst(BuildMenu(item.Row), Close);
    }

    public void RequestToolTip(PickerItem item)
    {
        _ = PickerBackgroundWork.RunAsync(() => LoadToolTipAsync(item), toasts);
    }

    /// <summary>Re-reads the data; a newer call cancels the one still running.</summary>
    public async Task ReloadAsync()
    {
        reloadSource?.Cancel();
        reloadSource?.Dispose();
        var source = new CancellationTokenSource();
        reloadSource = source;
        var repo = Workspace.Repo;
        if (repo is null)
        {
            ClearData();
            Refresh(null);
            return;
        }

        await LoadAsync(repo, source.Token);
        if (!source.IsCancellationRequested)
        {
            Refresh(SelectedItem?.Row.Id);
        }
    }

    public virtual void Dispose()
    {
        Workspace.FocusChanged -= OnFocusChanged;
        Workspace.RepositoryChanged -= OnRepositoryChanged;
        Gate.ModeChanged -= OnModeChanged;
        var source = reloadSource;
        reloadSource = null;
        source?.Cancel();
        source?.Dispose();
    }

    protected abstract Task LoadAsync(RepoContext repo, CancellationToken cancellationToken);

    protected abstract IReadOnlyList<PickerRow> BuildRows();

    protected abstract Task ActivateRowAsync(PickerRow row);

    protected abstract IReadOnlyList<MenuItemModel> BuildMenu(PickerRow row);

    protected virtual Task CreateNewAsync()
    {
        return Task.CompletedTask;
    }

    /// <summary>Updates what the status bar button shows; runs after every load, open or not.</summary>
    protected virtual void UpdateSummary()
    {
    }

    protected virtual void ClearData()
    {
    }

    protected virtual void OnTabSelected(PickerTab tab)
    {
    }

    protected virtual Task LoadToolTipAsync(PickerItem item)
    {
        return Task.CompletedTask;
    }

    /// <summary>Updates the button and, while open, the rows from data that changed outside a reload, such as a poll.</summary>
    protected void ReapplyData()
    {
        Refresh(SelectedItem?.Row.Id);
    }

    protected void ScheduleReload()
    {
        _ = PickerBackgroundWork.RunAsync(ReloadAsync, toasts);
    }

    partial void OnFilterChanged(string value)
    {
        ApplyFilter(null);
    }

    partial void OnIsOpenChanged(bool value)
    {
        if (!value)
        {
            coordinator.Closed(this);
            return;
        }

        coordinator.Opened(this);
        rows = BuildRows();
        ApplyFilter(null);
    }

    [RelayCommand]
    private void Toggle()
    {
        if (IsOpen)
        {
            Close();
            return;
        }

        Open();
    }

    [RelayCommand]
    private void Open()
    {
        if (!IsAvailable || IsOpen)
        {
            return;
        }

        Filter = string.Empty;
        IsOpen = true;
        ScheduleReload();
    }

    [RelayCommand]
    private void MoveDown()
    {
        Move(1);
    }

    [RelayCommand]
    private void MoveUp()
    {
        Move(-1);
    }

    [RelayCommand]
    private async Task ActivateAsync(PickerItem? item)
    {
        var target = item ?? SelectedItem;
        if (target is null || target.Row.IsDisabled)
        {
            return;
        }

        Close();
        await ActivateRowAsync(target.Row);
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        if (!HasAdd)
        {
            return;
        }

        Close();
        await CreateNewAsync();
    }

    [RelayCommand]
    private void SelectTab(PickerTab tab)
    {
        foreach (var candidate in Tabs)
        {
            candidate.IsSelected = ReferenceEquals(candidate, tab);
        }

        OnTabSelected(tab);
        rows = BuildRows();
        ApplyFilter(null);
    }

    private void Move(int delta)
    {
        if (Items.Count == 0)
        {
            return;
        }

        var index = SelectedItem is null ? -1 : IndexOf(SelectedItem);
        SelectedItem = Items[Math.Clamp(index + delta, 0, Items.Count - 1)];
    }

    private int IndexOf(PickerItem item)
    {
        for (var index = 0; index < Items.Count; index++)
        {
            if (ReferenceEquals(Items[index], item))
            {
                return index;
            }
        }

        return -1;
    }

    private void Refresh(string? keepId)
    {
        UpdateSummary();
        NotifyAvailability();
        if (!IsOpen)
        {
            return;
        }

        rows = BuildRows();
        ApplyFilter(keepId);
    }

    private void ApplyFilter(string? keepId)
    {
        Items = PickerFilter.Apply(rows, Filter);
        SelectedItem = PickerFilter.ChooseSelection(Items, Filter, keepId);
    }

    private void OnFocusChanged(object? sender, EventArgs e)
    {
        Close();
        NotifyAvailability();
        ScheduleReload();
    }

    private void OnRepositoryChanged(object? sender, RepoChangedEventArgs e)
    {
        if ((e.Flags & ReloadOn) != 0)
        {
            ScheduleReload();
        }
    }

    private void OnModeChanged(object? sender, EventArgs e)
    {
        Close();
        NotifyAvailability();
    }

    private void NotifyAvailability()
    {
        OnPropertyChanged(nameof(IsAvailable));
        OnPropertyChanged(nameof(UnavailableReason));
        OnPropertyChanged(nameof(ButtonToolTip));
    }
}
