using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Dialogs;
using cGitDiff.Menus;
using cGitDiff.Platform;
using cGitDiff.Settings;
using cGitDiff.Toasts;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.History;

/// <summary>The History page: the commit list with its graph, the search header and the details pane below it.</summary>
public sealed partial class HistoryViewModel : WorkspacePageViewModel, IDisposable, IHistoryGlobalHost
{
    public const string AnyAuthorText = "Any author";
    public const int MaxGraphLanes = 24;

    private const string FilteredHint = " · graph hidden while filtering";
    private const string CompareHint = " · Ctrl+click two commits to compare";

    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(300);

    private readonly IWorkspace workspace;
    private readonly IHistoryLogService logs;
    private readonly HistoryRepoInfoLoader infoLoader;
    private readonly IStatusService status;
    private readonly ISettingsStore settings;
    private readonly IWorkspaceViewState viewState;
    private readonly IWorkspaceNavigator navigator;
    private readonly IBisectSession bisect;
    private readonly IPlatformUiDispatcher dispatcher;
    private readonly TimeProvider time;
    private readonly HistoryCommitMenu commitMenu;
    private readonly HistoryCommitActions actions;
    private readonly IReadOnlyList<IMenuRefContributor> refMenuContributors;
    private readonly IWindowingService windows;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Lock sessionGate = new();
    private readonly HistoryGlobalViewModel? globalView;
    private readonly IHistoryCommitGraphWriter? commitGraph;

    private HistoryLoadSession? session;
    private HistoryRowContext? rowContext;
    private HistoryRepoInfo repoInfo = new(HistoryRefIndex.Empty, null);
    private CancellationTokenSource? searchDelay;
    private CancellationTokenSource? reloadCancellation;
    private Task loadTask = Task.CompletedTask;
    private bool isRestoring;
    private bool bisectWasActive;
    private bool isSubscribed;
    private int authorKeysSeen;
    private int selectedCommit = HistoryRowViewModel.NoCommit;
    private int comparedCommit = HistoryRowViewModel.NoCommit;
    private int loadGeneration;
    private GitObjectId pendingGoTo;
    private bool pendingGoToOpensDetails = true;

    [ObservableProperty]
    private HistoryViewKind viewKind = HistoryViewKind.Global;

    [ObservableProperty]
    private HistoryScopeKind scope = HistoryScopeKind.CurrentBranch;

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private bool usePickaxe;

    [ObservableProperty]
    private string selectedAuthor = AnyAuthorText;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private bool isEmpty;

    [ObservableProperty]
    private bool isFiltered;

    [ObservableProperty]
    private string? loadError;

    [ObservableProperty]
    private string statusText = string.Empty;

    [ObservableProperty]
    private int graphLaneCount = 1;

    [ObservableProperty]
    private bool isDetailsOpen;

    [ObservableProperty]
    private double detailsHeight;

    [ObservableProperty]
    private string currentBranchLabel = "HEAD";

    /// <summary>Wave 2 puts the Global canvas view model here; while it is null the Graph list shows for both views.</summary>
    [ObservableProperty]
    private object? globalContent;

    public HistoryViewModel(
        IWorkspace workspace,
        IHistoryLogService logs,
        HistoryRepoInfoLoader infoLoader,
        IStatusService status,
        ISettingsStore settings,
        IWorkspaceViewState viewState,
        IWorkspaceNavigator navigator,
        IBisectSession bisect,
        IAppModeGate gate,
        IPlatformUiDispatcher dispatcher,
        TimeProvider time,
        HistoryDetailsViewModel details,
        HistoryCommitMenu commitMenu,
        HistoryCommitActions actions,
        IEnumerable<IMenuRefContributor> refMenuContributors,
        IWindowingService windows,
        IDialogService dialogs,
        IToastService toasts)
        : this(workspace, logs, infoLoader, status, settings, viewState, navigator, bisect, gate, dispatcher, time, details, commitMenu, actions, refMenuContributors, windows, dialogs, toasts, null, null)
    {
    }

    public HistoryViewModel(
        IWorkspace workspace,
        IHistoryLogService logs,
        HistoryRepoInfoLoader infoLoader,
        IStatusService status,
        ISettingsStore settings,
        IWorkspaceViewState viewState,
        IWorkspaceNavigator navigator,
        IBisectSession bisect,
        IAppModeGate gate,
        IPlatformUiDispatcher dispatcher,
        TimeProvider time,
        HistoryDetailsViewModel details,
        HistoryCommitMenu commitMenu,
        HistoryCommitActions actions,
        IEnumerable<IMenuRefContributor> refMenuContributors,
        IWindowingService windows,
        IDialogService dialogs,
        IToastService toasts,
        HistoryGlobalViewModelFactory? globalFactory,
        IHistoryCommitGraphWriter? commitGraph)
    {
        this.commitGraph = commitGraph;
        this.workspace = workspace;
        this.logs = logs;
        this.infoLoader = infoLoader;
        this.status = status;
        this.settings = settings;
        this.viewState = viewState;
        this.navigator = navigator;
        this.bisect = bisect;
        this.dispatcher = dispatcher;
        this.time = time;
        this.commitMenu = commitMenu;
        this.actions = actions;
        this.refMenuContributors = refMenuContributors.ToList();
        this.windows = windows;
        this.dialogs = dialogs;
        this.toasts = toasts;
        Gate = gate;
        Details = details;
        Authors = [AnyAuthorText];
        Details.CloseRequested += OnDetailsCloseRequested;
        Details.OpenInWindowRequested += OnDetailsOpenInWindowRequested;
        Details.ParentRequested += OnDetailsParentRequested;
        Details.ClearComparisonRequested += OnDetailsClearComparisonRequested;
        Details.CanClearComparison = true;
        globalView = globalFactory?.Create(this);
        GlobalContent = globalView;
    }

    public HistoryRowList Rows { get; } = new();

    public HistoryDetailsViewModel Details { get; }

    public IAppModeGate Gate { get; }

    public ObservableCollection<string> Authors { get; }

    public bool IsBisectActive => bisect.IsActive;

    public string EmptyText => IsFiltered ? "No commits match" : "No commits yet";

    /// <summary>What follows the commit count in the header: why the graph is hidden, and how to compare two commits.</summary>
    public string StatusHint => IsGraphShown ? (IsFiltered ? FilteredHint : string.Empty) + CompareHint : string.Empty;

    public bool IsScopeEditable => !bisect.IsActive;

    public bool IsGlobalViewChosen => ViewKind == HistoryViewKind.Global;

    public bool IsGraphViewChosen => ViewKind == HistoryViewKind.Graph;

    public bool IsBranchScopeChosen => EffectiveScope == HistoryScopeKind.CurrentBranch;

    public bool IsAllRefsScopeChosen => EffectiveScope == HistoryScopeKind.AllRefs;

    /// <summary>True while the Graph list is the content, which is always the case until the Global canvas exists.</summary>
    public bool IsGraphShown => ViewKind == HistoryViewKind.Graph || GlobalContent is null;

    /// <summary>The scope git runs with: a bisect forces every ref so the whole range shows.</summary>
    public HistoryScopeKind EffectiveScope => bisect.IsActive ? HistoryScopeKind.AllRefs : Scope;

    /// <summary>Completes when the stream of the current load has ended or was cancelled; tests await it.</summary>
    public Task LoadTask => loadTask;

    /// <summary>Raised with a row index when the view should scroll that row into view.</summary>
    public event EventHandler<int>? ScrollToRowRequested;

    public override async Task ActivateAsync(object? parameter, CancellationToken cancellationToken)
    {
        if (workspace.Repo is null || workspace.WorktreeKey is null)
        {
            return;
        }

        RestoreState(workspace.WorktreeKey);
        Subscribe();
        globalView?.Activate();

        if (parameter is HistoryPageRequest request)
        {
            GoToAfterLoad(request.CommitId ?? await ResolveRefAsync(workspace.Repo, request.RefName, cancellationToken), true);
        }

        await ReloadAsync();
    }

    public override void Deactivate()
    {
        Unsubscribe();
        globalView?.Deactivate();
        session?.Cancel();
        CancelPendingWork();
        Details.Clear();
    }

    public void Dispose()
    {
        Deactivate();
        Details.CloseRequested -= OnDetailsCloseRequested;
        Details.OpenInWindowRequested -= OnDetailsOpenInWindowRequested;
        Details.ParentRequested -= OnDetailsParentRequested;
        Details.ClearComparisonRequested -= OnDetailsClearComparisonRequested;
        globalView?.Dispose();
        lifetime.Cancel();
        session?.Dispose();
        lifetime.Dispose();
    }

    partial void OnViewKindChanged(HistoryViewKind value)
    {
        OnPropertyChanged(nameof(IsGraphShown));
        OnPropertyChanged(nameof(StatusHint));
        OnPropertyChanged(nameof(IsGlobalViewChosen));
        OnPropertyChanged(nameof(IsGraphViewChosen));
        Remember(state => state with { View = value });

        if (value == HistoryViewKind.Global)
        {
            globalView?.Show();
        }
    }

    partial void OnIsFilteredChanged(bool value)
    {
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(StatusHint));
    }

    partial void OnGlobalContentChanged(object? value)
    {
        OnPropertyChanged(nameof(IsGraphShown));
        OnPropertyChanged(nameof(StatusHint));
    }

    partial void OnScopeChanged(HistoryScopeKind value)
    {
        DropExtraTip();
        OnScopeStateChanged();
        Remember(state => state with { Scope = value });

        if (!isRestoring)
        {
            _ = ReloadAsync();
        }
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!isRestoring)
        {
            _ = ReloadAfterDelayAsync();
        }
    }

    partial void OnUsePickaxeChanged(bool value)
    {
        if (!isRestoring && SearchText.Trim().Length > 0)
        {
            _ = ReloadAsync();
        }
    }

    partial void OnSelectedAuthorChanged(string value)
    {
        if (!isRestoring)
        {
            _ = ReloadAsync();
        }
    }

    partial void OnDetailsHeightChanged(double value)
    {
        Remember(state => state with { DetailsHeight = value });
    }

    [RelayCommand]
    private void SetView(HistoryViewKind kind)
    {
        ViewKind = kind;
    }

    [RelayCommand]
    private void SetScope(HistoryScopeKind kind)
    {
        Scope = kind;
    }

    [RelayCommand]
    private Task RefreshAsync()
    {
        return globalView is not null && !IsGraphShown ? globalView.ReloadAsync() : ReloadAsync();
    }

    [RelayCommand]
    private Task SearchNowAsync()
    {
        return ReloadAsync();
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
    }

    private void OnScopeStateChanged()
    {
        OnPropertyChanged(nameof(EffectiveScope));
        OnPropertyChanged(nameof(IsBranchScopeChosen));
        OnPropertyChanged(nameof(IsAllRefsScopeChosen));
        OnPropertyChanged(nameof(IsScopeEditable));
    }

    private void RestoreState(string worktreeKey)
    {
        isRestoring = true;

        try
        {
            HistoryViewState state = viewState.Get<HistoryViewState>(worktreeKey);
            HistorySettings defaults = settings.Get<HistorySettings>();
            ViewKind = state.View ?? defaults.DefaultView;
            Scope = state.Scope ?? defaults.Scope;
            DetailsHeight = state.DetailsHeight;
            bisectWasActive = bisect.IsActive;
        }
        finally
        {
            isRestoring = false;
        }
    }

    private void Remember(Func<HistoryViewState, HistoryViewState> change)
    {
        if (!isRestoring && workspace.WorktreeKey is { } key)
        {
            viewState.Update(key, change);
        }
    }

    private async Task ReloadAfterDelayAsync()
    {
        searchDelay?.Cancel();
        searchDelay?.Dispose();
        var delay = new CancellationTokenSource();
        searchDelay = delay;

        try
        {
            await Task.Delay(SearchDelay, time, delay.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await ReloadAsync();
    }

    private async Task<GitObjectId> ResolveRefAsync(RepoContext repo, string? refName, CancellationToken cancellationToken)
    {
        if (refName is null)
        {
            return default;
        }

        return await logs.ResolveAsync(repo, refName, cancellationToken) ?? default;
    }

    private void CancelPendingWork()
    {
        searchDelay?.Cancel();
        reloadCancellation?.Cancel();
    }
}
