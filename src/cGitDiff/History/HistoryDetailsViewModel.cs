using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Compare;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Diff;
using cGitDiff.FileTree;
using cGitDiff.Menus;

namespace cGitDiff.History;

/// <summary>The details pane: one commit or a comparison of two, with its files and the read-only diff of the picked file.</summary>
public sealed partial class HistoryDetailsViewModel : ObservableObject
{
    private const string BodySeparator = "\n";

    private readonly IHistoryLogService logs;
    private readonly IDiffService diffs;
    private readonly HistoryRepoInfoLoader infoLoader;
    private readonly HistoryCommitActions actions;
    private readonly HistoryCommitMenu menu;
    private readonly MenuFileAggregator fileMenus;
    private readonly CompareLauncher compare;
    private CancellationTokenSource? loadCancellation;
    private CancellationTokenSource? diffCancellation;
    private RepoContext? repo;
    private HistoryRepoInfo? repoInfo;
    private bool infoFromHost;
    private DiffTarget? fileTarget;
    private GitObjectId commitId;
    private string commitMessage = string.Empty;
    private bool commitIsMerge;
    private bool commitIsAncestorOfHead;

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string authorText = string.Empty;

    [ObservableProperty]
    private string dateText = string.Empty;

    [ObservableProperty]
    private string shortSha = string.Empty;

    [ObservableProperty]
    private string body = string.Empty;

    [ObservableProperty]
    private string? signatureBadge;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private bool isComparison;

    [ObservableProperty]
    private bool canOpenInWindow = true;

    [ObservableProperty]
    private IReadOnlyList<HistoryParentLink> parents = [];

    [ObservableProperty]
    private IReadOnlyList<HistoryFileRow> files = [];

    [ObservableProperty]
    private HistoryFileRow? selectedFile;

    [ObservableProperty]
    private object? selectedRow;

    public HistoryDetailsViewModel(
        IHistoryLogService logs,
        IDiffService diffs,
        DiffViewModel diff,
        IAppModeGate gate,
        HistoryRepoInfoLoader infoLoader,
        HistoryCommitActions actions,
        HistoryCommitMenu menu,
        MenuFileAggregator fileMenus,
        CompareLauncher compare)
    {
        this.logs = logs;
        this.diffs = diffs;
        this.infoLoader = infoLoader;
        this.actions = actions;
        this.menu = menu;
        this.fileMenus = fileMenus;
        this.compare = compare;
        Gate = gate;
        Diff = diff;
        Diff.IsReadOnly = true;
        FileTree = new FileTreeList<HistoryFileRow>(row => row.Path);
        FileTree.FolderToggled += OnFolderToggled;
    }

    public IAppModeGate Gate { get; }

    public DiffViewModel Diff { get; }

    /// <summary>The files under one row per folder, as the list shows them.</summary>
    public FileTreeList<HistoryFileRow> FileTree { get; }

    /// <summary>Set by the host that already read the repository info; left null, the pane reads it itself.</summary>
    public HistoryRepoInfo? RepoInfo
    {
        get => repoInfo;
        set
        {
            repoInfo = value;
            infoFromHost = value is not null;
        }
    }

    public bool HasBody => Body.Length > 0;

    public bool HasParents => Parents.Count > 0;

    public bool HasFiles => Files.Count > 0;

    public string FilesHeader => IsComparison ? $"{Files.Count} files differ" : $"Files ({Files.Count})";

    /// <summary>The commit shown, or empty while the pane shows a comparison or nothing.</summary>
    public GitObjectId CommitId => commitId;

    public RepoContext? Repo => repo;

    /// <summary>The older side of the comparison shown, or empty.</summary>
    public GitObjectId ComparisonFrom { get; private set; }

    /// <summary>The newer side of the comparison shown, or empty.</summary>
    public GitObjectId ComparisonTo { get; private set; }

    /// <summary>Raised when the user closes the pane; the host decides what closing means.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Raised with the commit or the pair of commits the user wants in a window of its own.</summary>
    public event EventHandler? OpenInWindowRequested;

    /// <summary>Raised when the user clicks a parent id; a host without a list shows the parent itself.</summary>
    public event EventHandler<GitObjectId>? ParentRequested;

    public Task ShowCommitAsync(RepoContext repository, GitObjectId id)
    {
        return RunAsync(repository, token => LoadCommitAsync(repository, id, token));
    }

    public Task ShowComparisonAsync(RepoContext repository, GitObjectId from, GitObjectId to)
    {
        return RunAsync(repository, token => LoadComparisonAsync(repository, from, to, token));
    }

    /// <summary>Forgets the shown commit and stops loading.</summary>
    public void Clear()
    {
        Cancel();
        commitId = GitObjectId.Empty;
        commitIsAncestorOfHead = false;
        Files = [];
        SelectedFile = null;
        Title = string.Empty;
        Error = null;
    }

    /// <summary>The commit menu for the shown commit, for the more button; empty while a comparison or nothing shows.</summary>
    public IReadOnlyList<MenuItemModel> BuildMoreMenu()
    {
        HistoryCommitTarget? target = CurrentTarget();
        bool onHeadHistory = commitIsAncestorOfHead;
        return target is null ? [] : menu.Build(target, [target.Id], commitMessage, _ => onHeadHistory);
    }

    /// <summary>The file menu of one file of the list, from every contributor; empty while nothing shows.</summary>
    public IReadOnlyList<MenuItemModel> BuildFileMenu(HistoryFileRow row)
    {
        if (repo is null)
        {
            return [];
        }

        GitObjectId at = IsComparison ? ComparisonTo : commitId;
        return at.IsEmpty ? [] : fileMenus.Build(repo, row.Path, MenuFileSource.Commit(at));
    }

    partial void OnBodyChanged(string value)
    {
        OnPropertyChanged(nameof(HasBody));
    }

    partial void OnParentsChanged(IReadOnlyList<HistoryParentLink> value)
    {
        OnPropertyChanged(nameof(HasParents));
        OnPropertyChanged(nameof(ParentsLabel));
        OnPropertyChanged(nameof(IsRootCommit));
    }

    partial void OnFilesChanged(IReadOnlyList<HistoryFileRow> value)
    {
        FileTree.Show(value);
        OnPropertyChanged(nameof(HasFiles));
        OnPropertyChanged(nameof(FilesHeader));
        OnPropertyChanged(nameof(EmptyFilesText));
    }

    partial void OnIsComparisonChanged(bool value)
    {
        OnPropertyChanged(nameof(FilesHeader));
        OnPropertyChanged(nameof(IsRootCommit));
        OnPropertyChanged(nameof(EmptyFilesText));
    }

    partial void OnSelectedFileChanged(HistoryFileRow? value)
    {
        SelectedRow = value;
        diffCancellation?.Cancel();
        diffCancellation?.Dispose();
        diffCancellation = null;

        if (value is null || repo is null || fileTarget is null)
        {
            Diff.Clear();
            return;
        }

        diffCancellation = new CancellationTokenSource();
        _ = Diff.LoadAsync(new DiffLocation(repo, fileTarget, value.Path, value.Change.OldPath), diffCancellation.Token);
    }

    // The list hands over whatever row it selects, and only a file row is a file to show.
    partial void OnSelectedRowChanged(object? value)
    {
        if (value is HistoryFileRow file)
        {
            SelectedFile = file;
        }
    }

    private void OnFolderToggled(object? sender, EventArgs e)
    {
        if (SelectedFile is { } file && FileTree.Shows(file))
        {
            SelectedRow = file;
        }
    }

    [RelayCommand]
    private void Close()
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void OpenInWindow()
    {
        OpenInWindowRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task CheckoutAsync()
    {
        if (CurrentTarget() is { } target)
        {
            await actions.CheckoutAsync(target);
        }
    }

    [RelayCommand]
    private async Task CherryPickAsync()
    {
        if (CurrentTarget() is { } target)
        {
            await actions.CherryPickAsync(target);
        }
    }

    [RelayCommand]
    private async Task RevertAsync()
    {
        if (CurrentTarget() is { } target)
        {
            await actions.RevertAsync(target);
        }
    }

    [RelayCommand]
    private void CopySha()
    {
        if (CurrentTarget() is { } target)
        {
            actions.CopySha(target);
        }
    }

    [RelayCommand]
    private async Task ShowParentAsync(HistoryParentLink link)
    {
        if (ParentRequested is null && repo is not null)
        {
            await ShowCommitAsync(repo, link.Id);
            return;
        }

        ParentRequested?.Invoke(this, link.Id);
    }

    private async Task RunAsync(RepoContext repository, Func<CancellationToken, Task> load)
    {
        Cancel();
        var cancellation = new CancellationTokenSource();
        loadCancellation = cancellation;
        repo = repository;
        IsLoading = true;
        Error = null;

        try
        {
            await RefreshInfoAsync(repository, cancellation.Token);
            await load(cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return;
        }
        catch (GitError ex)
        {
            Error = ex.Message;
            Files = [];
        }

        if (ReferenceEquals(loadCancellation, cancellation))
        {
            IsLoading = false;
        }
    }

    /// <summary>Reads the repository info again after the refs changed, for a pane that keeps its own info, such as a commit window.</summary>
    public async Task RefreshRepoInfoAsync()
    {
        if (infoFromHost || repo is not { } current)
        {
            return;
        }

        try
        {
            repoInfo = await infoLoader.LoadAsync(current, CancellationToken.None);
        }
        catch (GitError)
        {
            // The actions read the branches again before they act, so an old label is the worst that stays.
            return;
        }
    }

    // A pane without a host that keeps the info fresh, such as a commit window, reads it again each time so a branch switched meanwhile shows.
    private async Task RefreshInfoAsync(RepoContext repository, CancellationToken cancellationToken)
    {
        if (!infoFromHost || repoInfo is null)
        {
            repoInfo = await infoLoader.LoadAsync(repository, cancellationToken);
        }
    }

    private async Task LoadCommitAsync(RepoContext repository, GitObjectId id, CancellationToken cancellationToken)
    {
        HistoryCommitDetails details = await logs.GetDetailsAsync(repository, id, cancellationToken);
        HistoryCommitHeader header = details.Header;

        // The answer is known before commitId is set, so a menu built while a commit shows never guesses.
        commitIsAncestorOfHead = await IsAncestorOfHeadAsync(repository, id, cancellationToken);
        commitId = id;
        commitMessage = details.Message;
        commitIsMerge = header.IsMerge;
        IsComparison = false;
        Title = header.Subject;
        AuthorText = $"{header.AuthorName} <{header.AuthorEmail}>";
        AuthorName = header.AuthorName;
        DateText = HistoryTimeText.Exact(header.AuthorTime);
        ShortSha = id.ToShortString(HistoryParentLink.ShortLength);
        Body = BodyOf(details.Message);
        Parents = header.Parents.Select(parent => new HistoryParentLink(parent)).ToList();
        SignatureBadge = BadgeOf(details.Signature);
        ShowFiles(details.Files, new DiffTarget.CommitVsFirstParent(id));
    }

    private async Task LoadComparisonAsync(RepoContext repository, GitObjectId from, GitObjectId to, CancellationToken cancellationToken)
    {
        var target = new DiffTarget.CommitRange(from.ToString(), to.ToString(), false);
        IReadOnlyList<DiffFileChange> changes = await diffs.GetChangesAsync(repository, target, cancellationToken);
        commitId = GitObjectId.Empty;
        commitIsAncestorOfHead = false;
        commitMessage = string.Empty;
        ComparisonFrom = from;
        ComparisonTo = to;
        IsComparison = true;
        Title = $"Comparing {from.ToShortString(HistoryParentLink.ShortLength)} → {to.ToShortString(HistoryParentLink.ShortLength)}";
        AuthorText = string.Empty;
        AuthorName = string.Empty;
        DateText = string.Empty;
        ShortSha = string.Empty;
        Body = string.Empty;
        Parents = [];
        SignatureBadge = null;
        ShowFiles(changes, target);
    }

    private async Task<bool> IsAncestorOfHeadAsync(RepoContext repository, GitObjectId id, CancellationToken cancellationToken)
    {
        GitObjectId head = RepoInfo?.Refs.HeadId ?? GitObjectId.Empty;
        return !head.IsEmpty && await logs.IsAncestorAsync(repository, id, head, cancellationToken);
    }

    private void ShowFiles(IReadOnlyList<DiffFileChange> changes, DiffTarget target)
    {
        fileTarget = target;
        Files = changes.Select(change => new HistoryFileRow(change)).ToList();
        SelectedFile = FileTree.FirstFile;

        if (Files.Count == 0)
        {
            Diff.Clear();
        }
    }

    private HistoryCommitTarget? CurrentTarget()
    {
        if (repo is null || RepoInfo is null || commitId.IsEmpty)
        {
            return null;
        }

        return new HistoryCommitTarget(repo, commitId, Title, commitIsMerge, RepoInfo.Refs, RepoInfo.Remote);
    }

    private void Cancel()
    {
        loadCancellation?.Cancel();
        loadCancellation?.Dispose();
        loadCancellation = null;
        diffCancellation?.Cancel();
        diffCancellation?.Dispose();
        diffCancellation = null;
    }

    private static string BodyOf(string message)
    {
        int firstBreak = message.IndexOf(BodySeparator, StringComparison.Ordinal);
        return firstBreak < 0 ? string.Empty : message[(firstBreak + BodySeparator.Length)..].Trim();
    }

    private static string? BadgeOf(HistoryCommitSignature signature)
    {
        return signature switch
        {
            HistoryCommitSignature.None => null,
            HistoryCommitSignature.Good => "Signed",
            HistoryCommitSignature.Bad => "Bad signature",
            _ => "Signed, not verified",
        };
    }
}
