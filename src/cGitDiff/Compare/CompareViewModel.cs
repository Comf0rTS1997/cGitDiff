using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Blame;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Diff;
using cGitDiff.FileTree;
using cGitDiff.History;
using cGitDiff.Menus;

namespace cGitDiff.Compare;

/// <summary>The Compare window: the commits only one side has, the files that differ, and the read-only diff of the picked file or the changes of the picked commit.</summary>
public sealed partial class CompareViewModel : ObservableObject, IDisposable
{
    private const string HeadText = "HEAD";
    private const string PickTwoText = "Pick two branches, tags or commits to compare.";
    private const string OnlyInFormat = "Only in {0} ({1:N0})";
    private const string FilesFormat = "Files changed ({0:N0})";
    private const string MergeBaseLabelText = "merge base ";
    private const string NoMergeBaseText = "no common ancestor";
    private const string MainWorktreeText = "main worktree";
    private const string FilesDifferFormat = "{0:N0} {1} differ";
    private const string FileWord = "file";
    private const string FilesWord = "files";
    private const string CommitHeaderFormat = "Commit {0} · {1}";
    private const int ShortShaLength = 7;

    private readonly ICompareService compare;
    private readonly IRepoRefService refs;
    private readonly TimeProvider time;
    private readonly MenuFileAggregator fileMenus;
    private RepoContext? repo;
    private CompareSpec spec = new(HeadText, HeadText, true);
    private CompareSummary? summary;
    private CancellationTokenSource? loading;
    private CancellationTokenSource? filesLoading;

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string fromText = string.Empty;

    [ObservableProperty]
    private string toText = string.Empty;

    [ObservableProperty]
    private bool isWorkingTree;

    [ObservableProperty]
    private bool isThreeDot = true;

    [ObservableProperty]
    private string worktreeName = string.Empty;

    [ObservableProperty]
    private string filesDifferText = string.Empty;

    [ObservableProperty]
    private string leftHeader = string.Empty;

    [ObservableProperty]
    private string rightHeader = string.Empty;

    [ObservableProperty]
    private string filesHeader = string.Empty;

    [ObservableProperty]
    private string mergeBaseText = string.Empty;

    [ObservableProperty]
    private string mergeBaseLabel = string.Empty;

    [ObservableProperty]
    private string mergeBaseSha = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<string> refChoices = [];

    [ObservableProperty]
    private IReadOnlyList<CompareFileRow> files = [];

    [ObservableProperty]
    private CompareFileRow? selectedFile;

    [ObservableProperty]
    private object? selectedRow;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private bool isShowingCommit;

    public CompareViewModel(ICompareService compare, IRepoRefService refs, DiffViewModel diff, HistoryDetailsViewModel commit, TimeProvider time, MenuFileAggregator fileMenus)
    {
        this.compare = compare;
        this.refs = refs;
        this.time = time;
        this.fileMenus = fileMenus;
        Diff = diff;
        Diff.IsReadOnly = true;
        Commit = commit;
        Commit.CanOpenInWindow = false;
        Commit.CanClose = false;
        Commit.HasTitleBand = false;
        Commit.PropertyChanged += OnCommitChanged;
        Rows = new CompareRowList(RightCommits, LeftCommits);
        FileTree = new FileTreeList<CompareFileRow>(row => row.Path);
        FileTree.FolderToggled += OnFolderToggled;
    }

    public DiffViewModel Diff { get; }

    /// <summary>The details of the picked commit, in the pane of the diff while a commit row is picked.</summary>
    public HistoryDetailsViewModel Commit { get; }

    /// <summary>What the pane shows while a commit is picked, so the way back is never a guess.</summary>
    public string CommitHeaderText => string.Format(CommitHeaderFormat, Commit.ShortSha, Commit.Title);

    /// <summary>The one list of the window: the commits only the second side has, those only the first has, and the changed files, each behind a header.</summary>
    public CompareRowList Rows { get; }

    /// <summary>The changed files under one row per folder, as the files group of the list shows them.</summary>
    public FileTreeList<CompareFileRow> FileTree { get; }

    /// <summary>The file menu of one file of the list, from every contributor; the files on disk when the second side is the working tree.</summary>
    public IReadOnlyList<MenuItemModel> BuildFileMenu(CompareFileRow row)
    {
        if (repo is null || summary is null)
        {
            return [];
        }

        MenuFileSource source = summary.To is { } to ? MenuFileSource.Commit(to) : MenuFileSource.WorkingTree;
        return fileMenus.Build(repo, row.Path, source);
    }

    public ObservableCollection<CompareCommitRow> LeftCommits { get; } = [];

    public ObservableCollection<CompareCommitRow> RightCommits { get; } = [];

    public bool IsTwoDot => !IsThreeDot;

    public bool HasFiles => Files.Count > 0;

    /// <summary>True once a comparison finished and found nothing that differs.</summary>
    public bool HasNoDifferences => summary is not null && !IsLoading && Error is null && Files.Count == 0;

    public CompareSpec Spec => spec;

    /// <summary>True while only the first side is picked, so nothing runs git and the window starts in the box of the second.</summary>
    public bool NeedsSecondRef => spec.To is { Length: 0 };

    /// <summary>Raised when the user chose other refs, so whoever finds this window by its pair can follow it; toggling the dots does not raise it.</summary>
    public event EventHandler<CompareSpec>? SpecChanged;

    /// <summary>The load of the diff of the picked file; tests await it.</summary>
    internal Task LastDiffLoad { get; private set; } = Task.CompletedTask;

    /// <summary>The load of the picked commit; tests await it.</summary>
    internal Task LastCommitLoad { get; private set; } = Task.CompletedTask;

    /// <summary>Stops the loads that are still running when the window closes.</summary>
    public void Dispose()
    {
        loading?.Cancel();
        loading?.Dispose();
        filesLoading?.Cancel();
        filesLoading?.Dispose();
        Commit.PropertyChanged -= OnCommitChanged;
        Commit.Clear();
        Rows.Dispose();
        Diff.Clear();
    }

    /// <summary>Shows a comparison; the window opens at once and the lists fill in as git answers.</summary>
    public Task StartAsync(RepoContext repository, CompareSpec requested)
    {
        repo = repository;
        spec = requested;
        FromText = requested.From;
        ToText = requested.To ?? string.Empty;
        IsWorkingTree = requested.IsWorkingTree;
        IsThreeDot = requested.ThreeDot;
        WorktreeName = repository.IsMainWorktree ? MainWorktreeText : repository.DisplayName;
        Title = CompareKey.TitleOf(spec, repository.DisplayName);
        return ReloadAsync();
    }

    partial void OnIsThreeDotChanged(bool value)
    {
        OnPropertyChanged(nameof(IsTwoDot));
    }

    partial void OnFilesChanged(IReadOnlyList<CompareFileRow> value)
    {
        FileTree.Show(value);
        Rows.SetFiles(FileTree.Rows);
        OnPropertyChanged(nameof(HasFiles));
        OnPropertyChanged(nameof(HasNoDifferences));
    }

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(HasNoDifferences));
    }

    partial void OnErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasNoDifferences));
    }

    partial void OnSelectedFileChanged(CompareFileRow? value)
    {
        if (value is not null && !ReferenceEquals(SelectedRow, value))
        {
            SelectedRow = value;
        }

        if (value is null || repo is null || summary is null)
        {
            Diff.Clear();
            LastDiffLoad = Task.CompletedTask;
            return;
        }

        DiffTarget target = value.IsUntracked ? new DiffTarget.WorkingTreeVsIndex() : summary.TargetFor(IsThreeDot);
        LastDiffLoad = Diff.LoadAsync(new DiffLocation(repo, target, value.Path, value.OldPath), CancellationToken.None);
    }

    // The list hands over whatever row it selects; a folder row is neither a file nor a commit and changes nothing.
    partial void OnSelectedRowChanged(object? value)
    {
        switch (value)
        {
            case CompareFileRow file:
                IsShowingCommit = false;
                SelectedFile = file;
                break;
            case CompareCommitRow commitRow:
                ShowCommit(commitRow);
                break;
        }
    }

    partial void OnIsShowingCommitChanged(bool value)
    {
        OnPropertyChanged(nameof(CommitHeaderText));
    }

    private void OnFolderToggled(object? sender, EventArgs e)
    {
        Rows.SetFiles(FileTree.Rows);

        if (!IsShowingCommit && SelectedFile is { } file && FileTree.Shows(file))
        {
            SelectedRow = file;
        }
    }

    private void OnCommitChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HistoryDetailsViewModel.Title) or nameof(HistoryDetailsViewModel.ShortSha))
        {
            OnPropertyChanged(nameof(CommitHeaderText));
        }
    }

    private void ShowCommit(CompareCommitRow row)
    {
        if (repo is null)
        {
            return;
        }

        IsShowingCommit = true;
        LastCommitLoad = Commit.ShowCommitAsync(repo, row.Id);
    }

    [RelayCommand]
    private void BackToComparison()
    {
        IsShowingCommit = false;
        SelectedRow = SelectedFile;
    }

    partial void OnLeftHeaderChanged(string value)
    {
        Rows.LeftHeader.Text = value;
    }

    partial void OnRightHeaderChanged(string value)
    {
        Rows.RightHeader.Text = value;
    }

    partial void OnFilesHeaderChanged(string value)
    {
        Rows.FilesHeader.Text = value;
    }

    [RelayCommand]
    private Task ApplyRefsAsync()
    {
        string from = FromText.Trim();
        string? to = IsWorkingTree ? null : ToText.Trim();

        if (from.Length == 0 || to is { Length: 0 })
        {
            Error = PickTwoText;
            return Task.CompletedTask;
        }

        CompareSpec previous = spec;
        spec = new CompareSpec(from, to, IsThreeDot);

        if (repo is not null)
        {
            Title = CompareKey.TitleOf(spec, repo.DisplayName);
        }

        if (previous.From != spec.From || previous.To != spec.To)
        {
            SpecChanged?.Invoke(this, spec);
        }

        return ReloadAsync();
    }

    [RelayCommand(CanExecute = nameof(CanSwap))]
    private Task SwapAsync()
    {
        (FromText, ToText) = (ToText, FromText);
        return ApplyRefsAsync();
    }

    [RelayCommand]
    private Task SetThreeDotAsync()
    {
        return ChangeDotsAsync(true);
    }

    [RelayCommand]
    private Task SetTwoDotAsync()
    {
        return ChangeDotsAsync(false);
    }

    private bool CanSwap()
    {
        return !IsWorkingTree;
    }

    private async Task ChangeDotsAsync(bool threeDot)
    {
        if (IsThreeDot == threeDot)
        {
            return;
        }

        IsThreeDot = threeDot;
        spec = spec.WithThreeDot(threeDot);

        if (repo is not null)
        {
            Title = CompareKey.TitleOf(spec, repo.DisplayName);
        }

        if (summary is not null && loading is not null)
        {
            Error = null;
            CancellationToken token = loading.Token;
            await GuardAsync(() => RunFilesAsync(summary, token), token);
        }

        if (Error is not null)
        {
            Files = [];
            SelectedFile = null;
            FilesHeader = string.Empty;
        }
    }

    // Cancelled loads are dropped and git failures are shown in the window; anything else is a bug and surfaces.
    private async Task GuardAsync(Func<Task> work, CancellationToken token)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception) when (exception is GitError or BlameRevisionNotFoundException or IOException)
        {
            Error = exception.Message;
        }
    }

    private async Task ReloadAsync()
    {
        if (repo is null)
        {
            return;
        }

        loading?.Cancel();
        loading?.Dispose();
        var source = new CancellationTokenSource();
        loading = source;
        CancellationToken token = source.Token;
        IsLoading = true;
        Error = null;
        ClearResults();

        RepoContext repository = repo;
        await GuardAsync(() => LoadAllAsync(repository, token), token);

        if (ReferenceEquals(loading, source))
        {
            IsLoading = false;
        }
    }

    private void ClearResults()
    {
        summary = null;
        IsShowingCommit = false;
        Commit.Clear();
        LeftCommits.Clear();
        RightCommits.Clear();
        Rows.Hide();
        SelectedRow = null;
        Files = [];
        SelectedFile = null;
        LeftHeader = string.Empty;
        RightHeader = string.Empty;
        FilesHeader = string.Empty;
        FilesDifferText = string.Empty;
        MergeBaseText = string.Empty;
        MergeBaseLabel = string.Empty;
        MergeBaseSha = string.Empty;
    }

    private async Task LoadAllAsync(RepoContext repository, CancellationToken token)
    {
        Task choices = LoadChoicesAsync(repository, token);

        if (NeedsSecondRef)
        {
            Error = PickTwoText;
            await choices;
            return;
        }

        CompareSummary resolved = await compare.GetSummaryAsync(repository, spec, token);
        summary = resolved;
        OnPropertyChanged(nameof(HasNoDifferences));
        ShowSummary(resolved);
        Task left = ReadSideAsync(repository, resolved, CompareSide.LeftOnly, LeftCommits, token);
        Task right = ReadSideAsync(repository, resolved, CompareSide.RightOnly, RightCommits, token);
        Task fileList = RunFilesAsync(resolved, token);
        await Task.WhenAll(choices, left, right, fileList);
    }

    private void ShowSummary(CompareSummary resolved)
    {
        Rows.Show(!resolved.IsWorkingTree);
        LeftHeader = string.Format(OnlyInFormat, FromText, resolved.LeftOnly);
        RightHeader = string.Format(OnlyInFormat, ToText, resolved.RightOnly);
        MergeBaseSha = resolved.MergeBase is { } mergeBase ? mergeBase.ToShortString(ShortShaLength) : string.Empty;
        MergeBaseLabel = resolved.MergeBase is not null ? MergeBaseLabelText : resolved.IsWorkingTree ? string.Empty : NoMergeBaseText;
        MergeBaseText = MergeBaseLabel + MergeBaseSha;
    }

    private async Task LoadChoicesAsync(RepoContext repository, CancellationToken token)
    {
        RepoRefs all = await refs.GetRefsAsync(repository, token);
        List<string> choices = [HeadText];
        choices.AddRange(all.Branches.Select(branch => branch.Name));
        choices.AddRange(all.RemoteBranches.Select(branch => branch.Name));
        choices.AddRange(all.Tags.Select(tag => tag.Name));
        RefChoices = choices;
    }

    private async Task ReadSideAsync(RepoContext repository, CompareSummary resolved, CompareSide side, ObservableCollection<CompareCommitRow> target, CancellationToken token)
    {
        DateTimeOffset now = time.GetUtcNow();

        await foreach (HistoryCommitBatch batch in compare.StreamSideAsync(repository, resolved, side, token))
        {
            // A batch that arrives after a newer comparison cleared the lists belongs to the old one.
            token.ThrowIfCancellationRequested();

            foreach (HistoryCommitHeader header in batch.Commits)
            {
                target.Add(new CompareCommitRow(header, now));
            }
        }
    }

    private async Task RunFilesAsync(CompareSummary resolved, CancellationToken parentToken)
    {
        if (repo is null)
        {
            return;
        }

        filesLoading?.Cancel();
        filesLoading?.Dispose();
        var source = CancellationTokenSource.CreateLinkedTokenSource(parentToken);
        filesLoading = source;

        try
        {
            IReadOnlyList<CompareFile> listed = await compare.GetFilesAsync(repo, resolved, IsThreeDot, source.Token);
            source.Token.ThrowIfCancellationRequested();
            CompareFileRow[] rows = [.. listed.Select(file => new CompareFileRow(file))];
            Files = rows;
            FilesHeader = string.Format(FilesFormat, rows.Length);
            FilesDifferText = string.Format(FilesDifferFormat, rows.Length, rows.Length == 1 ? FileWord : FilesWord);
            SelectedFile = FileTree.FirstFile;
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested && !parentToken.IsCancellationRequested)
        {
            // A newer file list took over, for example after the dots were toggled.
            return;
        }
    }
}
