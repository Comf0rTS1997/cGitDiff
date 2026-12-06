using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Blame;
using cGitDiff.Core.Blame;
using cGitDiff.Core.Diff;
using cGitDiff.Core.FileHistory;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Diff;
using cGitDiff.Menus;
using cGitDiff.Platform;
using cGitDiff.Toasts;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.History;

/// <summary>The File history page: the commits that changed one file, newest first and rename-aware, and that file's diff in the picked commit.</summary>
public sealed partial class HistoryFilePageViewModel : WorkspacePageViewModel
{
    private const string NoFileText = "Open the history of a file from the Changes list, the files of a commit or the palette.";
    private const string EmptyText = "No committed history for this file yet";
    private const string CountFormat = "{0:N0} commits";
    private const string RowGroup = "filehistory.row";

    private readonly IWorkspace workspace;
    private readonly IWorkspaceNavigator navigator;
    private readonly IFileHistoryService history;
    private readonly BlameLauncher launcher;
    private readonly IPlatformClipboardService clipboard;
    private readonly IToastService toasts;
    private readonly TimeProvider time;
    private CancellationTokenSource? loading;
    private RepoContext? repo;

    [ObservableProperty]
    private string path = string.Empty;

    [ObservableProperty]
    private HistoryFileCommitRow? selectedRow;

    [ObservableProperty]
    private string countText = string.Empty;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private bool isLoading;

    public HistoryFilePageViewModel(
        IWorkspace workspace,
        IWorkspaceNavigator navigator,
        IFileHistoryService history,
        BlameLauncher launcher,
        IPlatformClipboardService clipboard,
        IToastService toasts,
        DiffViewModel diff,
        TimeProvider time)
    {
        this.workspace = workspace;
        this.navigator = navigator;
        this.history = history;
        this.launcher = launcher;
        this.clipboard = clipboard;
        this.toasts = toasts;
        this.time = time;
        Diff = diff;
        Diff.IsReadOnly = true;
    }

    public DiffViewModel Diff { get; }

    public ObservableCollection<HistoryFileCommitRow> Rows { get; } = [];

    /// <summary>The commit shown first, or null for HEAD.</summary>
    public string? StartRevision { get; private set; }

    public bool CanGoBack => navigator.CanGoBack;

    /// <summary>The load of the diff of the picked commit; tests await it.</summary>
    internal Task LastDiffLoad { get; private set; } = Task.CompletedTask;

    /// <summary>The path of the file in the picked commit, so a blame from here follows a rename.</summary>
    public string FocusedPath => SelectedRow?.Entry.Path ?? Path;

    /// <summary>The picked commit, or null when none is picked.</summary>
    public string? FocusedRevision => SelectedRow?.Entry.Header.Id.ToString();

    public override async Task ActivateAsync(object? parameter, CancellationToken cancellationToken)
    {
        if (parameter is not HistoryFilePageRequest request || workspace.Repo is not { } repository)
        {
            Error = NoFileText;
            return;
        }

        repo = repository;
        Path = request.Path;
        StartRevision = request.Revision;
        navigator.PropertyChanged += OnNavigatorChanged;
        loading?.Cancel();
        loading?.Dispose();
        var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        loading = source;
        await LoadAsync(repository, source.Token);
    }

    public override void Deactivate()
    {
        navigator.PropertyChanged -= OnNavigatorChanged;
        loading?.Cancel();
        loading?.Dispose();
        loading = null;
        Diff.Clear();
    }

    /// <summary>The context menu of a commit row.</summary>
    public IReadOnlyList<MenuItemModel> BuildRowMenu(HistoryFileCommitRow row)
    {
        return
        [
            new MenuItemModel { Header = "Show commit in History", Icon = SymbolRegular.Open24, Command = new AsyncRelayCommand(() => launcher.OpenCommitAsync(row.Entry.Header.Id)), Group = RowGroup, Order = 0 },
            new MenuItemModel { Header = "Blame at this commit", Icon = SymbolRegular.TextAlignLeft24, Command = new AsyncRelayCommand(() => OpenBlameOfAsync(row)), Group = RowGroup, Order = 1 },
            new MenuItemModel { Header = "Copy commit id", Icon = SymbolRegular.Copy24, Command = new RelayCommand(() => CopySha(row)), Group = RowGroup, Order = 2 },
        ];
    }

    partial void OnSelectedRowChanged(HistoryFileCommitRow? value)
    {
        OnPropertyChanged(nameof(FocusedPath));
        OnPropertyChanged(nameof(FocusedRevision));

        if (value is null || repo is null)
        {
            Diff.Clear();
            LastDiffLoad = Task.CompletedTask;
            return;
        }

        var location = new DiffLocation(repo, new DiffTarget.CommitVsFirstParent(value.Entry.Header.Id), value.Entry.Path, value.Entry.OldPath);
        LastDiffLoad = Diff.LoadAsync(location, loading?.Token ?? CancellationToken.None);
    }

    // The first commit is picked by itself, so a file the diff cannot read must not end the app from this fire-and-forget load.
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private Task GoBackAsync()
    {
        return navigator.GoBackAsync();
    }

    [RelayCommand]
    private Task OpenBlameAsync()
    {
        return SelectedRow is { } row ? OpenBlameOfAsync(row) : launcher.OpenBlameAsync(Path, StartRevision, null);
    }

    private Task OpenBlameOfAsync(HistoryFileCommitRow row)
    {
        return launcher.OpenBlameAsync(row.Entry.Path, row.Entry.Header.Id.ToString(), null);
    }

    private void CopySha(HistoryFileCommitRow row)
    {
        clipboard.SetText(row.Entry.Header.Id.ToString());
        toasts.Success("Commit id copied");
    }

    private void OnNavigatorChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(CanGoBack));
        GoBackCommand.NotifyCanExecuteChanged();
    }

    private async Task LoadAsync(RepoContext repository, CancellationToken token)
    {
        IsLoading = true;
        Error = null;
        Rows.Clear();
        SelectedRow = null;
        CountText = string.Empty;

        try
        {
            await ReadRowsAsync(repository, token);
            Error = Rows.Count == 0 ? EmptyText : null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception) when (exception is GitError or BlameRevisionNotFoundException)
        {
            Error = exception.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task ReadRowsAsync(RepoContext repository, CancellationToken token)
    {
        DateTimeOffset now = time.GetUtcNow();

        await foreach (FileHistoryBatch batch in history.StreamAsync(repository, Path, StartRevision, token))
        {
            token.ThrowIfCancellationRequested();

            foreach (FileHistoryEntry entry in batch.Entries)
            {
                Rows.Add(new HistoryFileCommitRow(entry, now, Path));
            }

            CountText = string.Format(CountFormat, Rows.Count);
            SelectedRow ??= Rows.FirstOrDefault();
        }
    }
}
