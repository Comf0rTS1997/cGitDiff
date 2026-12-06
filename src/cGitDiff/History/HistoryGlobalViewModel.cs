using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Status;
using cGitDiff.Menus;
using cGitDiff.Platform;
using cGitDiff.Stash;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.History;

/// <summary>The Global view: a map of every commit object with its own camera, search and legend; the heavy work lives in the layout and the chunk renderer.</summary>
public sealed partial class HistoryGlobalViewModel : ObservableObject, IDisposable
{
    public const string SearchPlaceholder = "Search message, author, SHA or branch";
    private const int ThrottleMilliseconds = 80;
    private const int SearchDelayMilliseconds = 150;
    private const int PercentScale = 100;
    private const double FinePercentBelowZoom = 0.1;
    private const string FinePercentFormat = "0.0##";
    private const string WholePercentFormat = "0";

    private readonly IHistoryGlobalHost host;
    private readonly IWorkspace workspace;
    private readonly HistoryGlobalLoader loader;
    private readonly HistoryRepoInfoLoader infoLoader;
    private readonly IStatusService status;
    private readonly IBisectSession bisect;
    private readonly IAppModeGate gate;
    private readonly IPlatformUiDispatcher dispatcher;
    private readonly TimeProvider time;
    private readonly HistoryCommitMenu commitMenu;
    private readonly IReadOnlyList<IMenuRefContributor> refMenus;
    private readonly StashActions stashActions;
    private readonly IWorkspaceNavigator navigator;
    private readonly IToastService toasts;
    private readonly HistoryGlobalGlyphText text;
    private readonly CancellationTokenSource lifetime = new();

    private CancellationTokenSource? loadCancellation;
    private CancellationTokenSource? searchCancellation;
    private HistoryRepoInfo repoInfo = new(HistoryRefIndex.Empty, null);
    private HistoryGlobalLayout? layout;
    private HistoryGlobalSearchResult? search;
    private bool isActive;
    private int notifyPending;
    private string? loadedKey;
    private bool needsInitialCenter = true;
    private long lastNotifyTicks;
    private int selectedRow = NoRow;
    private int comparedRow = NoRow;
    private int hitIndex = NoRow;

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private string hitText = string.Empty;

    [ObservableProperty]
    private bool hasHits;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private bool isEmpty;

    [ObservableProperty]
    private string zoomText = "100%";

    [ObservableProperty]
    private bool isFit;

    [ObservableProperty]
    private bool isBisecting;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadError))]
    private string? loadError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTooltip))]
    private HistoryGlobalTooltip? tooltip;

    [ObservableProperty]
    private double tooltipX;

    [ObservableProperty]
    private double tooltipY;

    [ObservableProperty]
    private double tooltipBottom;

    public HistoryGlobalViewModel(
        IHistoryGlobalHost host,
        IWorkspace workspace,
        HistoryGlobalLoader loader,
        HistoryRepoInfoLoader infoLoader,
        IStatusService status,
        IBisectSession bisect,
        IAppModeGate gate,
        IPlatformUiDispatcher dispatcher,
        TimeProvider time,
        HistoryCommitMenu commitMenu,
        IEnumerable<IMenuRefContributor> refMenus,
        StashActions stashActions,
        IWorkspaceNavigator navigator,
        IToastService toasts,
        HistoryGlobalGlyphText text)
    {
        this.host = host;
        this.workspace = workspace;
        this.loader = loader;
        this.infoLoader = infoLoader;
        this.status = status;
        this.bisect = bisect;
        this.gate = gate;
        this.dispatcher = dispatcher;
        this.time = time;
        this.commitMenu = commitMenu;
        this.refMenus = refMenus.ToList();
        this.stashActions = stashActions;
        this.navigator = navigator;
        this.toasts = toasts;
        this.text = text;
        Replay = new HistoryGlobalReplayViewModel(this, time, dispatcher);
        Camera.Changed += OnCameraChanged;
    }

    public const int NoRow = -1;

    public HistoryGlobalCamera Camera { get; } = new();

    public ObservableCollection<HistoryGlobalLegendItem> Legend { get; } = [];

    public HistoryGlobalGlyphText Text => text;

    /// <summary>The layout the canvas draws, or null before the first batch arrived.</summary>
    public HistoryGlobalLayout? Layout => layout;

    public int SelectedRow => IsReplaying ? NoRow : selectedRow;

    public int ComparedRow => IsReplaying ? NoRow : comparedRow;

    public bool IsNormalMode => gate.IsNormal;

    public bool HasTooltip => Tooltip is not null;

    public bool HasLoadError => LoadError is not null;

    /// <summary>Raised on the UI thread when the layout changed; the canvas draws again.</summary>
    public event EventHandler? LayoutChanged;

    /// <summary>Raised when the selection or the comparison changed.</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Raised when the canvas should draw again although the layout did not change, such as after the camera moved.</summary>
    public event EventHandler? CameraChanged;

    public void Dispose()
    {
        Deactivate();
        Replay.Dispose();
        Camera.Changed -= OnCameraChanged;
        lifetime.Cancel();
        layout?.Dispose();
        pendingLayout?.Dispose();
        layout = null;
        pendingLayout = null;
        lifetime.Dispose();
    }

    [RelayCommand]
    private void ZoomIn()
    {
        SuspendReplayFollow();
        Camera.ZoomStep(true);
    }

    [RelayCommand]
    private void ZoomOut()
    {
        SuspendReplayFollow();
        Camera.ZoomStep(false);
    }

    [RelayCommand]
    private void FitAll()
    {
        SuspendReplayFollow();
        Camera.Fit();
    }

    [RelayCommand]
    private void Refocus()
    {
        CenterOnHead();
    }

    [RelayCommand]
    private void NextHit()
    {
        StepHit(1);
    }

    [RelayCommand]
    private void PreviousHit()
    {
        StepHit(-1);
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
    }

    partial void OnSearchTextChanged(string value)
    {
        _ = GuardAsync(() => SearchAfterDelayAsync(value), "Could not search the map");
    }

    private void OnCameraChanged(object? sender, EventArgs e)
    {
        string format = Camera.Zoom < FinePercentBelowZoom ? FinePercentFormat : WholePercentFormat;
        ZoomText = (Camera.Zoom * PercentScale).ToString(format, System.Globalization.CultureInfo.CurrentCulture) + "%";
        IsFit = Camera.IsFit;

        if (IsReplaying)
        {
            PlaceReplayTooltip();
        }

        CameraChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Runs work that nobody awaits, so a failure ends as a message to the user instead of an unobserved exception.</summary>
    private async Task GuardAsync(Func<Task> work, string failure)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            toasts.Warning($"{failure}: {ex.Message}");
        }
    }

    private void RaiseSelectionChanged()
    {
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
