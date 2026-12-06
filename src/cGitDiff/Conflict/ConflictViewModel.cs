using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.AppModes;
using cGitDiff.Core.Conflict;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Rebase;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Conflict;

/// <summary>The Conflict page: the list of conflicted files and the three-way view of the selected one.</summary>
public sealed partial class ConflictViewModel : WorkspacePageViewModel
{
    private const string ResolveFirstReason = "Resolve every conflict marker in the result first";
    private const string LoadingReason = "The file is still loading";
    private const string NoBaseReason = "This file has no common ancestor to show";

    private readonly IWorkspace workspace;
    private readonly IConflictService conflicts;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;
    private readonly IWorkspaceNavigator navigator;
    private readonly ISettingsStore settings;
    private readonly IShellRepoMonitor monitor;
    private readonly IRebaseContinuation continuation;
    private readonly SemaphoreSlim reloadGate = new(1, 1);
    private CancellationTokenSource? load;
    private string? requestedPath;
    private CancellationToken pageToken;
    private Task loadTask = Task.CompletedTask;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderStatus))]
    private ConflictFileItem? selectedFile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTextEditorVisible), nameof(IsActionPanelVisible), nameof(IsBinary), nameof(IsContentConflict), nameof(KindText), nameof(HasBase), nameof(BaseToolTip))]
    private ConflictFileContent? content;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTextEditorVisible), nameof(IsActionPanelVisible), nameof(ChunkSummary), nameof(StatusText), nameof(CanMarkResolved), nameof(MarkResolvedToolTip), nameof(ResultChoices), nameof(HeaderStatus), nameof(OursChunkLines), nameof(TheirsChunkLines))]
    private ConflictResolutionModel? resolution;

    [ObservableProperty]
    private ConflictPane oursPane = EmptyPane;

    [ObservableProperty]
    private ConflictPane theirsPane = EmptyPane;

    [ObservableProperty]
    private ConflictPane resultPane = EmptyPane;

    [ObservableProperty]
    private ConflictPane basePane = EmptyPane;

    [ObservableProperty]
    private string oursLabel = "ours";

    [ObservableProperty]
    private string theirsLabel = "theirs";

    [ObservableProperty]
    private bool showBase;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChunkSummary))]
    private int currentChunk;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMarkResolved), nameof(MarkResolvedToolTip))]
    private bool isLoading;

    [ObservableProperty]
    private int revealRequest;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(PageTitle), nameof(HeaderStatus), nameof(CanContinue), nameof(ContinueLabel), nameof(EmptyText))]
    private bool hasLoaded;

    public ConflictViewModel(
        IWorkspace workspace,
        IConflictService conflicts,
        IOperationRunner runner,
        IDialogService dialogs,
        IToastService toasts,
        IWorkspaceNavigator navigator,
        ISettingsStore settings,
        IShellRepoMonitor monitor,
        IRebaseContinuation continuation,
        IAppModeGate gate)
    {
        this.monitor = monitor;
        this.continuation = continuation;
        this.workspace = workspace;
        this.conflicts = conflicts;
        this.runner = runner;
        this.dialogs = dialogs;
        this.toasts = toasts;
        this.navigator = navigator;
        this.settings = settings;
        Gate = gate;
    }

    public ObservableCollection<ConflictFileItem> Files { get; } = [];

    public IAppModeGate Gate { get; }

    /// <summary>The read of the selected file that is still running, so a test can wait for it.</summary>
    internal Task PendingLoad => loadTask;

    /// <summary>Raised when something outside the page, such as the palette, asks to find text in the panes.</summary>
    public event EventHandler? FindRequested;

    /// <summary>Completes when the selected file has been read, so a command that acts on it can start.</summary>
    public Task WhenLoadedAsync()
    {
        return loadTask;
    }

    public bool IsEmpty => HasLoaded && Files.Count == 0;

    public bool IsTextEditorVisible => Content is { IsBinary: false, IsContentConflict: true } && Resolution is not null;

    public bool IsActionPanelVisible => Content is { IsInConflict: true } && !IsTextEditorVisible;

    public bool IsBinary => Content?.IsBinary == true;

    public bool IsContentConflict => Content?.IsContentConflict == true;

    public IReadOnlyList<ConflictResolution>? ResultChoices => Resolution?.Choices;

    public string KindText => Content is null ? string.Empty : ConflictFileItem.TextOf(Content.Kind);

    public bool HasBase => Content?.BaseText is not null && Content.IsContentConflict;

    public string? BaseToolTip => HasBase ? null : NoBaseReason;

    public int ChunkCount => Resolution?.ChunkCount ?? 0;

    public string ChunkSummary => ChunkCount == 0 ? "no conflict chunks" : $"conflict {CurrentChunk + 1} of {ChunkCount}";

    public string StatusText => Resolution switch
    {
        null => string.Empty,
        { IsEdited: true } => "Result edited by hand",
        { ChunkCount: 0 } => "No conflict markers",
        var model => $"{model.ResolvedCount} of {model.ChunkCount} chunk{(model.ChunkCount == 1 ? string.Empty : "s")} resolved",
    };

    public string PageTitle => IsEmpty ? "Conflicts" : "Resolve conflicts";

    /// <summary>The line after the file selector: how far the file is, and which file of how many.</summary>
    public string HeaderStatus => IsEmpty || SelectedFile is null ? string.Empty : $"{StatusText} · file {Files.IndexOf(SelectedFile) + 1} of {Files.Count}";

    public IReadOnlyList<int> OursChunkLines => Resolution?.Document.Chunks.Select(chunk => chunk.Ours.Count).ToList() ?? [];

    public IReadOnlyList<int> TheirsChunkLines => Resolution?.Document.Chunks.Select(chunk => chunk.Theirs.Count).ToList() ?? [];

    /// <summary>The state the repository is stopped in, which the empty state's button carries on with.</summary>
    private RepoStateKind StoppedKind => monitor.Current.State.IsInProgress ? monitor.Current.State.Kind : RepoStateKind.None;

    public bool CanContinue => StoppedKind != RepoStateKind.None;

    public string ContinueLabel => StoppedKind switch
    {
        RepoStateKind.None => string.Empty,
        RepoStateKind.Merge => "Commit merge",
        var kind => $"Continue {KindName(kind)}",
    };

    public string EmptyText => CanContinue ? $"Continue the {KindName(StoppedKind)} from the bar above, or here." : "Nothing left to resolve.";

    /// <summary>Off while a file is loading, so the result on screen is never saved over another file.</summary>
    public bool CanMarkResolved => !IsLoading && Resolution is { HasMarkers: false } && Content?.Path == SelectedFile?.Path;

    public string? MarkResolvedToolTip => CanMarkResolved ? null : IsLoading ? LoadingReason : ResolveFirstReason;

    private static ConflictPane EmptyPane { get; } = new(string.Empty, []);

    public override async Task ActivateAsync(object? parameter, CancellationToken cancellationToken)
    {
        pageToken = cancellationToken;
        requestedPath = parameter is ConflictPageRequest request ? request.Path : parameter as string;
        workspace.RepositoryChanged += OnRepositoryChanged;
        monitor.Changed += OnMonitorChanged;
        await ReloadListAsync(cancellationToken);
    }

    public override void Deactivate()
    {
        workspace.RepositoryChanged -= OnRepositoryChanged;
        monitor.Changed -= OnMonitorChanged;
        load?.Cancel();
        load?.Dispose();
        load = null;
    }

    public void RequestFind()
    {
        FindRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Called by the view for each edit of the result pane.</summary>
    public void OnResultEdited(string text)
    {
        if (Resolution is not { } model || string.Equals(text, model.ResultText, StringComparison.Ordinal))
        {
            return;
        }

        model.SetEditedText(text);
        RaiseResultStateChanged();
    }

    /// <summary>Reads the list again and keeps the selected file when it is still in conflict.</summary>
    internal async Task ReloadListAsync(CancellationToken cancellationToken)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        // One reload at a time, so two refreshes that overlap cannot both edit the list.
        await reloadGate.WaitAsync(cancellationToken);
        try
        {
            SyncFiles(await conflicts.ListAsync(repo, cancellationToken));
            SelectAfterReload();
        }
        finally
        {
            reloadGate.Release();
        }
    }

    private void SelectAfterReload()
    {
        HasLoaded = true;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(HeaderStatus));
        OnPropertyChanged(nameof(CanContinue));
        OnPropertyChanged(nameof(ContinueLabel));
        OnPropertyChanged(nameof(EmptyText));
        var wanted = requestedPath;
        requestedPath = null;

        if (wanted is not null)
        {
            SelectedFile = Files.FirstOrDefault(file => file.Path == wanted) ?? SelectedFile;
        }

        if (SelectedFile is null || !Files.Contains(SelectedFile))
        {
            SelectedFile = Files.FirstOrDefault();
        }
    }

    private void SyncFiles(IReadOnlyList<ConflictFileEntry> entries)
    {
        var wanted = entries.Select(entry => entry.Path).ToHashSet(StringComparer.Ordinal);

        for (var i = Files.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(Files[i].Path))
            {
                Files.RemoveAt(i);
            }
        }

        for (var i = 0; i < entries.Count; i++)
        {
            var at = IndexOfPath(entries[i].Path);

            if (at < 0)
            {
                Files.Insert(i, new ConflictFileItem(entries[i]));
            }
            else if (at != i)
            {
                Files.Move(at, i);
            }
        }
    }

    private int IndexOfPath(string path)
    {
        for (var i = 0; i < Files.Count; i++)
        {
            if (Files[i].Path == path)
            {
                return i;
            }
        }

        return -1;
    }

    partial void OnSelectedFileChanged(ConflictFileItem? value)
    {
        load?.Cancel();
        load?.Dispose();
        load = new CancellationTokenSource();
        ApplyContent(null);
        loadTask = LoadFileAsync(value, load.Token);
    }

    private void OnRepositoryChanged(object? sender, RepoChangedEventArgs e)
    {
        if (e.Flags.HasFlag(RepoChangeFlags.Index) || e.Flags.HasFlag(RepoChangeFlags.State))
        {
            _ = RefreshListAfterChangeAsync();
        }
    }

    private async Task RefreshListAfterChangeAsync()
    {
        try
        {
            await ReloadListAsync(pageToken);
        }
        catch (OperationCanceledException) when (pageToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception) when (exception is GitError or IOException)
        {
            toasts.Error(exception.Message);
        }
    }

    private async Task LoadFileAsync(ConflictFileItem? file, CancellationToken cancellationToken)
    {
        if (file is null || workspace.Repo is not { } repo)
        {
            ApplyContent(null);
            return;
        }

        IsLoading = true;
        try
        {
            var loaded = await conflicts.ReadAsync(repo, file.Path, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ApplyContent(loaded);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception) when (exception is GitError or IOException)
        {
            ApplyContent(null);
            toasts.Error(exception.Message);
        }

        IsLoading = false;
    }

    private void ApplyContent(ConflictFileContent? loaded)
    {
        Content = loaded;
        Resolution = loaded?.Document is { } document && loaded.IsContentConflict ? new ConflictResolutionModel(document) : null;
        CurrentChunk = 0;
        ShowBase = false;
        BasePane = new ConflictPane(loaded?.BaseText ?? string.Empty, []);
        OursLabel = loaded?.Document?.Chunks.FirstOrDefault()?.OursLabel is { Length: > 0 } ours ? ours : "ours";
        TheirsLabel = loaded?.Document?.Chunks.FirstOrDefault()?.TheirsLabel is { Length: > 0 } theirs ? theirs : "theirs";
        ApplyPanes(loaded);
        RevealRequest++;
    }

    private void ApplyPanes(ConflictFileContent? loaded)
    {
        if (Resolution is { } model)
        {
            OursPane = model.Document.ChunkCount == 0 ? new ConflictPane(loaded?.OursText ?? string.Empty, []) : model.Document.BuildSidePane(ConflictSide.Ours);
            TheirsPane = model.Document.ChunkCount == 0 ? new ConflictPane(loaded?.TheirsText ?? string.Empty, []) : model.Document.BuildSidePane(ConflictSide.Theirs);
            ResultPane = model.ResultPane;
            return;
        }

        OursPane = new ConflictPane(loaded?.OursText ?? string.Empty, []);
        TheirsPane = new ConflictPane(loaded?.TheirsText ?? string.Empty, []);
        ResultPane = EmptyPane;
    }

    private void OnMonitorChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(CanContinue));
        OnPropertyChanged(nameof(ContinueLabel));
        OnPropertyChanged(nameof(EmptyText));
    }

    private static string KindName(RepoStateKind kind)
    {
        return kind == RepoStateKind.CherryPick ? "cherry-pick" : kind.ToString().ToLowerInvariant();
    }

    internal void RaiseResultStateChanged()
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(HeaderStatus));
        OnPropertyChanged(nameof(OursChunkLines));
        OnPropertyChanged(nameof(TheirsChunkLines));
        OnPropertyChanged(nameof(CanMarkResolved));
        OnPropertyChanged(nameof(MarkResolvedToolTip));
        OnPropertyChanged(nameof(ResultChoices));
        ResultPane = Resolution?.ResultPane ?? EmptyPane;
    }
}
