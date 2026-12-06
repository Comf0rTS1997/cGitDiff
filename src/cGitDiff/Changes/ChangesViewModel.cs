using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.AppModes;
using cGitDiff.Core.Git;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Workspace;

namespace cGitDiff.Changes;

/// <summary>The Changes page: the grouped file list, the selection, the diff of the selected file and the commit box.</summary>
public sealed partial class ChangesViewModel : WorkspacePageViewModel, IDisposable
{
    private readonly IWorkspace workspace;
    private readonly IStatusService statusService;
    private readonly ILfsMarkProvider lfsMarks;
    private readonly RepoStateReader stateReader;
    private readonly ChangesStateStore state;
    private readonly IWorkspaceNavigator navigator;
    private readonly ChangesMenuFactory menus;
    private readonly ChangesOperations operations;
    private readonly ChangesCommandHub hub;
    private readonly ChangesRefreshCoalescer refresher;
    private readonly string? worktreeKey;
    private readonly RepoContext? pageRepo;
    private readonly HashSet<string> collapsedFolders = new(StringComparer.Ordinal);
    private CancellationTokenSource lifetime = new();
    private StatusWorkingTree? lastStatus;
    private IReadOnlyDictionary<string, LfsMark> lastLfsMarks = new Dictionary<string, LfsMark>();
    private CancellationTokenSource? marksCancellation;
    private RepoContext? marksRepo;
    private Task marksTask = Task.CompletedTask;
    private int pendingFlags;
    private bool rebuildingForInput;
    private bool isActive;
    private bool isDisposed;

    [ObservableProperty]
    private string filter = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAsList))]
    private bool showAsTree;

    [ObservableProperty]
    private ChangesCounts counts = ChangesCounts.None;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatusError))]
    private string? statusError;

    [ObservableProperty]
    private bool isClean;

    [ObservableProperty]
    private double listWidth;

    public ChangesViewModel(
        IWorkspace workspace,
        IStatusService statusService,
        ILfsMarkProvider lfsMarks,
        RepoStateReader stateReader,
        ChangesStateStore state,
        IAppModeGate gate,
        IWorkspaceNavigator navigator,
        ChangesMenuFactory menus,
        ChangesOperations operations,
        ChangesDiffHost diffHost,
        ChangesCommitViewModel commit,
        ChangesCommandHub hub,
        ChangesSlide slide)
    {
        this.workspace = workspace;
        this.statusService = statusService;
        this.lfsMarks = lfsMarks;
        this.stateReader = stateReader;
        this.state = state;
        this.navigator = navigator;
        this.menus = menus;
        this.operations = operations;
        this.hub = hub;
        Gate = gate;
        DiffHost = diffHost;
        Commit = commit;
        Slide = slide;
        Selection = new ChangesSelection();
        Selection.Changed += OnSelectionChanged;
        refresher = new ChangesRefreshCoalescer(RefreshCoreAsync);

        // Focus moves to the next worktree before this page is released, so the worktree is fixed here, not read later.
        worktreeKey = state.CurrentKey;
        pageRepo = workspace.Repo;
    }

    /// <summary>Raised when the view should scroll a file into sight.</summary>
    public event EventHandler<ChangesFileItem>? ScrollRequested;

    /// <summary>Raised when the diff pane should take the keyboard focus.</summary>
    public event EventHandler? DiffFocusRequested;

    public IAppModeGate Gate { get; }

    public ChangesDiffHost DiffHost { get; }

    public ChangesCommitViewModel Commit { get; }

    public ChangesSelection Selection { get; }

    /// <summary>Tells the view which rows a refresh moves between the staged and unstaged groups, so they slide there.</summary>
    public ChangesSlide Slide { get; }

    public ChangesItemCollection Items { get; } = [];

    public bool HasStatusError => StatusError is not null;

    /// <summary>The worktree folder, shown on the clean-tree page.</summary>
    public string RepoPath => pageRepo?.WorktreeRoot ?? string.Empty;

    public bool ShowAsList => !ShowAsTree;

    public bool PrimaryIsConflict => Selection.Primary?.IsConflict == true;

    /// <summary>The headline of the conflict card, as the demo words it.</summary>
    public string ConflictTitle => Selection.Primary is { IsConflict: true } primary ? $"{primary.FileName} has conflicts" : string.Empty;

    /// <summary>Completes when the LFS badges of the latest refresh are on the rows; tests await it.</summary>
    public Task PendingMarks => marksTask;

    public override async Task ActivateAsync(object? parameter, CancellationToken cancellationToken)
    {
        // The navigator may start an activation after it released the page, and a released page must stay asleep.
        if (isDisposed)
        {
            return;
        }

        isActive = true;
        lifetime = new CancellationTokenSource();
        ShowAsTree = state.ShowAsTree;
        ListWidth = state.ViewOf(worktreeKey).ListWidth;
        workspace.RepositoryChanged += OnRepositoryChanged;
        hub.Attach(Commit);

        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        await Commit.InitializeAsync(linked.Token);
        Interlocked.Or(ref pendingFlags, (int)RepoChangeFlags.All);
        await refresher.RequestAsync(linked.Token);

        if (parameter is ChangesPageRequest { Path: { } path } && Selection.SelectPath(path))
        {
            ScrollToPrimary();
        }
    }

    public override void Deactivate()
    {
        if (!isActive)
        {
            return;
        }

        isActive = false;
        workspace.RepositoryChanged -= OnRepositoryChanged;
        hub.Detach();
        Commit.SaveDraft();
        SaveListWidth(ListWidth);
        lifetime.Cancel();
        marksCancellation?.Cancel();
        DiffHost.Detach();
    }

    public void Dispose()
    {
        isDisposed = true;
        Deactivate();
        Selection.Changed -= OnSelectionChanged;
        marksCancellation?.Dispose();
        lifetime.Dispose();
    }

    public void SaveListWidth(double width)
    {
        if (width <= 0)
        {
            return;
        }

        ListWidth = width;
        state.UpdateView(worktreeKey, view => view with { ListWidth = width });
    }

    partial void OnFilterChanged(string value)
    {
        RebuildForInput();
    }

    partial void OnShowAsTreeChanged(bool value)
    {
        state.SetShowAsTree(value);
        RebuildForInput();
    }

    private async void OnRepositoryChanged(object? sender, RepoChangedEventArgs e)
    {
        if (isDisposed)
        {
            return;
        }

        Interlocked.Or(ref pendingFlags, (int)(e.Flags == RepoChangeFlags.None ? RepoChangeFlags.All : e.Flags));
        await refresher.RequestAsync(lifetime.Token);
    }

    private async Task RefreshCoreAsync(CancellationToken cancellationToken)
    {
        var flags = (RepoChangeFlags)Interlocked.Exchange(ref pendingFlags, 0);
        bool primaryChanged;

        if (pageRepo is not { } repo)
        {
            Show(null, new Dictionary<string, LfsMark>(), false);
            return;
        }

        if (!Equals(workspace.Repo, repo))
        {
            return;
        }

        try
        {
            ForgetMarksOfAnotherRepo(repo);
            StatusWorkingTree status = await statusService.GetStatusAsync(repo, state.Untracked, cancellationToken);
            RepoState repoState = await stateReader.ReadAsync(repo, cancellationToken);

            // A read that finished after the page was left or disposed must not touch the list or start more work.
            cancellationToken.ThrowIfCancellationRequested();
            primaryChanged = Show(status, lastLfsMarks, repoState.Kind == RepoStateKind.Merge);
            StatusError = null;
            StartMarks(repo, status, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception) when (exception is GitError or IOException)
        {
            StatusError = $"The status could not be read: {exception.Message}";
            return;
        }

        if (!primaryChanged)
        {
            await DiffHost.RefreshAsync(Selection.Primary, flags);
        }
    }

    private void ForgetMarksOfAnotherRepo(RepoContext repo)
    {
        if (!Equals(marksRepo, repo))
        {
            marksRepo = repo;
            lastLfsMarks = new Dictionary<string, LfsMark>();
        }
    }

    private void StartMarks(RepoContext repo, StatusWorkingTree status, CancellationToken cancellationToken)
    {
        if (isDisposed || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        marksCancellation?.Cancel();
        marksCancellation?.Dispose();
        marksCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        marksTask = ApplyMarksAsync(repo, status, marksCancellation.Token);
    }

    private async Task ApplyMarksAsync(RepoContext repo, StatusWorkingTree status, CancellationToken cancellationToken)
    {
        try
        {
            string[] paths = [.. status.Entries.Select(entry => entry.Path)];
            IReadOnlyDictionary<string, LfsMark> marks = await lfsMarks.GetMarksAsync(repo, paths, cancellationToken);

            if (!cancellationToken.IsCancellationRequested && ReferenceEquals(lastStatus, status))
            {
                ApplyMarksInPlace(marks);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception) when (exception is GitError or IOException)
        {
            StatusError = $"The LFS badges could not be read: {exception.Message}";
        }
    }

    private void ApplyMarksInPlace(IReadOnlyDictionary<string, LfsMark> marks)
    {
        lastLfsMarks = marks;

        foreach (ChangesListItem item in Items)
        {
            if (item is ChangesFileItem file)
            {
                file.ApplyLfs(marks.GetValueOrDefault(file.Path));
            }
        }
    }

    /// <summary>Takes a fresh status; returns true when the selection moved to another file, which has loaded its own diff.</summary>
    private bool Show(StatusWorkingTree? status, IReadOnlyDictionary<string, LfsMark> marks, bool isMerging)
    {
        bool unchanged = status is not null && lastStatus is not null && SameStatus(lastStatus, status);
        lastStatus = status;
        lastLfsMarks = marks;
        bool primaryChanged = false;

        if (!unchanged)
        {
            Counts = status is null ? ChangesCounts.None : CountsOf(status.Entries);
            IsClean = status is not null && status.Entries.Length == 0;
            primaryChanged = Rebuild();
        }

        Commit.ApplyStatus(status?.Header ?? new StatusBranchHeader(null, GitObjectId.Empty, null, 0, 0), Counts, isMerging);
        return primaryChanged;
    }

    /// <summary>Rebuilds for a keystroke or click; a diff load that follows waits until the input has been handled.</summary>
    private void RebuildForInput()
    {
        rebuildingForInput = true;

        try
        {
            Rebuild();
        }
        finally
        {
            rebuildingForInput = false;
        }
    }

    private bool Rebuild()
    {
        StatusEntry[] entries = lastStatus?.Entries ?? [];
        var options = new ChangesListOptions(Filter, ShowAsTree, collapsedFolders);
        ChangesListContent content = ChangesListBuilder.Build(entries, lastLfsMarks, options);
        // A rebuild for input keeps the status, so no file can change group and the rows need no comparing.
        IReadOnlyList<ChangesSlideMove> moves = rebuildingForInput ? [] : Slide.Leave(Items, content.Items);
        ChangesItemSync.Apply(Items, content.Items);
        bool primaryChanged = Selection.Attach(Items);
        OnPropertyChanged(nameof(PrimaryIsConflict));
        OnPropertyChanged(nameof(ConflictTitle));
        Slide.Arrive(moves);
        return primaryChanged;
    }

    private static bool SameStatus(StatusWorkingTree left, StatusWorkingTree right)
    {
        return left.Header == right.Header && left.Entries.AsSpan().SequenceEqual(right.Entries);
    }

    private static ChangesCounts CountsOf(StatusEntry[] entries)
    {
        int conflicts = 0;
        int staged = 0;
        int unstaged = 0;
        int untracked = 0;

        foreach (StatusEntry entry in entries)
        {
            conflicts += entry.IsConflicted ? 1 : 0;
            staged += entry.IsStaged ? 1 : 0;
            unstaged += entry.IsUnstaged ? 1 : 0;
            untracked += entry.IsUntracked ? 1 : 0;
        }

        return new ChangesCounts(conflicts, staged, unstaged, unstaged - untracked, untracked);
    }

    private void ScrollToPrimary()
    {
        if (Selection.Primary is { } primary)
        {
            ScrollRequested?.Invoke(this, primary);
        }
    }

    private async void OnSelectionChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(PrimaryIsConflict));
        OnPropertyChanged(nameof(ConflictTitle));
        ScrollToPrimary();

        if (rebuildingForInput)
        {
            await Task.Yield();
        }

        await DiffHost.ShowAsync(Selection.Primary);
    }

    private void RaiseDiffFocusRequested()
    {
        DiffFocusRequested?.Invoke(this, EventArgs.Empty);
    }
}
