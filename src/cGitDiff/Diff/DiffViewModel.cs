using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Lfs;
using cGitDiff.Menus;
using cGitDiff.Safety;
using cGitDiff.Settings;

namespace cGitDiff.Diff;

/// <summary>The view model of DiffView: hosts create one, set its inputs and handle its requests; they never touch the control.</summary>
public sealed partial class DiffViewModel : ObservableObject
{
    private readonly IDiffService? diffs;
    private readonly IDiffContentReader? contents;
    private readonly ILfsMarkProvider? lfsMarks;
    private readonly ISettingsStore? settings;
    private readonly ISafetyGuard? safety;
    private readonly DiffFileActions? fileActions;
    private readonly DiffActiveView? activeView;
    private readonly IReadOnlyList<IMenuFileContributor> menuContributors;
    private bool? appliedCollapse;

    /// <summary>The file diff to show; null shows nothing.</summary>
    [ObservableProperty]
    private DiffFile? source;

    [ObservableProperty]
    private DiffViewMode mode = DiffViewMode.Split;

    /// <summary>True on the Changes page: hunk headers then carry stage, unstage and discard buttons.</summary>
    [ObservableProperty]
    private bool isStagingMode;

    [ObservableProperty]
    private bool isReadOnly;

    [ObservableProperty]
    private DiffOptions options = DiffOptions.Standard;

    /// <summary>True while this view shows the unchanged regions from the file, between the real hunks, instead of collapsed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsContextActive))]
    [NotifyPropertyChangedFor(nameof(ContextToolTip))]
    private bool isWholeFile;

    /// <summary>True while a file too long to show whole is kept collapsed, although this view would show it whole.</summary>
    [ObservableProperty]
    private bool isLargeFileCollapsed;

    /// <summary>The LFS state of the file, or null when it is not an LFS file.</summary>
    [ObservableProperty]
    private LfsMark? lfsMark;

    /// <summary>Where the diff comes from; set by LoadAsync, or by a host that loads the diff itself.</summary>
    [ObservableProperty]
    private DiffLocation? location;

    /// <summary>Which diff is shown when staging; derived from the location, and set by a host that only sets Source.</summary>
    [ObservableProperty]
    private DiffStagingSide? stagingSide;

    [ObservableProperty]
    private DiffViewState state = DiffViewState.Empty;

    [ObservableProperty]
    private DiffDocumentModel? document;

    [ObservableProperty]
    private DiffSettings displaySettings = new();

    [ObservableProperty]
    private DiffSelection selection = DiffSelection.Empty;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private string? errorMessage;

    /// <summary>The view model with no services, for host unit tests; loading and menus need the full constructor.</summary>
    public DiffViewModel()
        : this(null, null, null, null, null, null, null, [])
    {
    }

    public DiffViewModel(
        IDiffService diffs,
        IDiffContentReader contents,
        ILfsMarkProvider lfsMarks,
        ISettingsStore settings,
        ISafetyGuard safety,
        DiffFileActions fileActions,
        DiffActiveView activeView,
        IEnumerable<IMenuFileContributor> menuContributors)
        : this(diffs, contents, lfsMarks, settings, safety, fileActions, activeView, menuContributors.ToList())
    {
    }

    private DiffViewModel(
        IDiffService? diffs,
        IDiffContentReader? contents,
        ILfsMarkProvider? lfsMarks,
        ISettingsStore? settings,
        ISafetyGuard? safety,
        DiffFileActions? fileActions,
        DiffActiveView? activeView,
        IReadOnlyList<IMenuFileContributor> menuContributors)
    {
        this.diffs = diffs;
        this.contents = contents;
        this.lfsMarks = lfsMarks;
        this.settings = settings;
        this.safety = safety;
        this.fileActions = fileActions;
        this.activeView = activeView;
        this.menuContributors = menuContributors;
        SyncFromSettings();
    }

    /// <summary>Raised when the user asks to stage, unstage or discard a hunk or lines; the patch is ready to apply.</summary>
    public event EventHandler<DiffStagingRequest>? StagingRequested;

    public event EventHandler<DiffFileRequest>? OpenFileRequested;

    public event EventHandler<DiffFileRequest>? BlameRequested;

    public event EventHandler<DiffPatchRequest>? CopyPatchRequested;

    public event EventHandler<DiffPatchRequest>? SavePatchRequested;

    /// <summary>Raised for the view to scroll to the next or previous change.</summary>
    public event EventHandler<DiffNavigationDirection>? NavigationRequested;

    /// <summary>Raised for the view to open its find bar, from the palette or a menu; Ctrl+F in the text does the same inside the view.</summary>
    public event EventHandler? FindRequested;

    public void RequestStaging(DiffStagingRequest request)
    {
        StagingRequested?.Invoke(this, request);
    }

    public void RequestOpenFile(DiffFileRequest request)
    {
        OpenFileRequested?.Invoke(this, request);
    }

    public void RequestBlame(DiffFileRequest request)
    {
        BlameRequested?.Invoke(this, request);
    }

    public void RequestCopyPatch(DiffPatchRequest request)
    {
        CopyPatchRequested?.Invoke(this, request);
    }

    public void RequestSavePatch(DiffPatchRequest request)
    {
        SavePatchRequested?.Invoke(this, request);
    }

    [RelayCommand]
    private void NextChange()
    {
        NavigationRequested?.Invoke(this, DiffNavigationDirection.Next);
    }

    [RelayCommand]
    private void Find()
    {
        FindRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void PreviousChange()
    {
        NavigationRequested?.Invoke(this, DiffNavigationDirection.Previous);
    }
}
