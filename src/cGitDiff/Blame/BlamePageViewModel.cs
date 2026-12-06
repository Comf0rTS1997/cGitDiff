using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Blame;
using cGitDiff.Core.FileHistory;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Diff;
using cGitDiff.Menus;
using cGitDiff.Platform;
using cGitDiff.Settings;
using cGitDiff.Toasts;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Blame;

/// <summary>The Blame page: the file text shows at once and the annotations fill in as git streams them.</summary>
public sealed partial class BlamePageViewModel : WorkspacePageViewModel
{
    public const string WorkingCopyText = "Working copy";

    private const string NoFileText = "Open the blame of a file from the Changes list, the files of a commit or the palette.";
    private const string BinaryText = "This is a binary file, so it has no lines to blame.";
    private const string AnnotatingFormat = "Annotating… {0:N0} of {1:N0} lines";
    private const string DoneFormat = "{0:N0} lines";
    private const string BlameBeforeFormat = "Blaming {0} as it was before {1}. Back returns.";
    private const int ShortShaLength = 7;
    private const string HeadText = "HEAD";
    private const string MoreGroup = "blame.more";

    private readonly IWorkspace workspace;
    private readonly IWorkspaceNavigator navigator;
    private readonly BlameLauncher launcher;
    private readonly IBlameService blame;
    private readonly IHistoryLogService logs;
    private readonly IRepoRefService refs;
    private readonly ISettingsStore settings;
    private readonly IToastService toasts;
    private readonly IPlatformClipboardService clipboard;
    private readonly TimeProvider time;
    private readonly Dictionary<GitObjectId, string> bodies = [];
    private CancellationTokenSource? loading;
    private bool isRestoringOptions;

    [ObservableProperty]
    private string path = string.Empty;

    [ObservableProperty]
    private string revisionText = WorkingCopyText;

    [ObservableProperty]
    private string text = string.Empty;

    [ObservableProperty]
    private BlameLineMap lines = new(0);

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private string statusText = string.Empty;

    [ObservableProperty]
    private bool ignoreWhitespace;

    [ObservableProperty]
    private bool detectMoves;

    [ObservableProperty]
    private bool useSyntax = true;

    [ObservableProperty]
    private IReadOnlyList<string> revisionChoices = [WorkingCopyText];

    [ObservableProperty]
    private BlameCardViewModel? card;

    public BlamePageViewModel(
        IWorkspace workspace,
        IWorkspaceNavigator navigator,
        BlameLauncher launcher,
        IBlameService blame,
        IHistoryLogService logs,
        IFileHistoryService fileHistory,
        IRepoRefService refs,
        ISettingsStore settings,
        IToastService toasts,
        IPlatformClipboardService clipboard,
        TimeProvider time)
    {
        this.workspace = workspace;
        this.navigator = navigator;
        this.launcher = launcher;
        this.blame = blame;
        this.logs = logs;
        this.fileHistory = fileHistory;
        this.refs = refs;
        this.settings = settings;
        this.toasts = toasts;
        this.clipboard = clipboard;
        this.time = time;
    }

    /// <summary>The revision being blamed, or null for the working copy.</summary>
    public string? Revision { get; private set; }

    /// <summary>The line to scroll to once the text is shown, or null.</summary>
    public int? FocusLine { get; private set; }

    public bool CanGoBack => navigator.CanGoBack;

    public bool CanGoForward => navigator.CanGoForward;

    public DateTimeOffset Now => time.GetUtcNow();

    /// <summary>Raised on the UI thread after a batch of annotations was applied, so the gutter redraws.</summary>
    public event EventHandler? AnnotationsChanged;

    /// <summary>Raised on the UI thread with the 1-based line the page should scroll to and select.</summary>
    public event EventHandler<int>? ScrollToLineRequested;

    /// <summary>Raised when the user asks to search the text, such as from the palette; the view opens its search panel.</summary>
    public event EventHandler? FindRequested;

    /// <summary>Asks the view to open the search panel on the text.</summary>
    public void RequestFind()
    {
        FindRequested?.Invoke(this, EventArgs.Empty);
    }

    public override async Task ActivateAsync(object? parameter, CancellationToken cancellationToken)
    {
        if (parameter is not BlamePageRequest request || workspace.Repo is not { } repo)
        {
            Error = NoFileText;
            return;
        }

        Path = request.Path;
        PathText = request.Path;
        Revision = request.Revision;
        IsPickingRevision = false;
        RevisionText = request.Revision ?? WorkingCopyText;
        FocusLine = request.Line;
        RestoreOptions();
        navigator.PropertyChanged += OnNavigatorChanged;
        Task header = LoadHeaderAsync(repo, cancellationToken);
        await LoadAsync(repo, cancellationToken);
        await header;
    }

    public override void Deactivate()
    {
        navigator.PropertyChanged -= OnNavigatorChanged;
        loading?.Cancel();
        loading?.Dispose();
        loading = null;
    }

    /// <summary>Shows the hover card of the block under the line, loading its full message once.</summary>
    public async Task ShowCardAsync(int line, CancellationToken cancellationToken)
    {
        BlameChunk? chunk = Lines.ChunkAt(line);

        if (chunk is null || workspace.Repo is not { } repo)
        {
            Card = null;
            return;
        }

        if (ReferenceEquals(Card?.Chunk, chunk))
        {
            return;
        }

        var shown = new BlameCardViewModel(chunk, Now, new BlameCardActions(OpenCommitAsync, BlameBeforeAsync, ShowDiffAsync, CopySha, HideCard));
        Card = shown;

        if (!chunk.Commit.IsUncommitted)
        {
            shown.Body = await ReadBodyAsync(repo, chunk.Commit, cancellationToken);
        }
    }

    public void HideCard()
    {
        Card = null;
    }

    /// <summary>The ⋯ menu of the header.</summary>
    public IReadOnlyList<MenuItemModel> BuildMoreMenu()
    {
        return
        [
            new MenuItemModel { Header = "Copy path", Icon = SymbolRegular.Copy24, Command = CopyPathCommand, Group = MoreGroup, Order = 0 },
            new MenuItemModel { Header = "Reload", Icon = SymbolRegular.ArrowClockwise24, Command = ReloadCommand, Group = MoreGroup, Order = 1 },
        ];
    }

    partial void OnIgnoreWhitespaceChanged(bool value)
    {
        OnOptionChanged();
    }

    partial void OnDetectMovesChanged(bool value)
    {
        OnOptionChanged();
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private Task GoBackAsync()
    {
        return navigator.GoBackAsync();
    }

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private Task GoForwardAsync()
    {
        return navigator.GoForwardAsync();
    }

    [RelayCommand]
    private Task ApplyRevisionAsync()
    {
        string? requested = RevisionOf(RevisionText);
        IsPickingRevision = false;

        if (string.Equals(requested, Revision, StringComparison.Ordinal) || Path.Length == 0)
        {
            return Task.CompletedTask;
        }

        return launcher.OpenBlameAsync(Path, requested, null);
    }

    [RelayCommand]
    private Task ReloadAsync()
    {
        return workspace.Repo is { } repo ? LoadAsync(repo, CancellationToken.None) : Task.CompletedTask;
    }

    [RelayCommand]
    private Task OpenFileHistoryAsync()
    {
        return launcher.OpenFileHistoryAsync(Path, Revision);
    }

    [RelayCommand]
    private void CopyPath()
    {
        clipboard.SetText(Path);
        toasts.Success("Path copied");
    }

    private static string? RevisionOf(string revisionText)
    {
        string trimmed = revisionText.Trim();
        return trimmed.Length == 0 || string.Equals(trimmed, WorkingCopyText, StringComparison.OrdinalIgnoreCase) ? null : trimmed;
    }

    private void RestoreOptions()
    {
        BlameSettings saved = settings.Get<BlameSettings>();
        isRestoringOptions = true;
        IgnoreWhitespace = saved.IgnoreWhitespace;
        DetectMoves = saved.DetectMoves;
        isRestoringOptions = false;
        UseSyntax = settings.Get<DiffSettings>().SyntaxHighlighting;
    }

    private void OnOptionChanged()
    {
        if (isRestoringOptions)
        {
            return;
        }

        settings.Update<BlameSettings>(current => current with { IgnoreWhitespace = IgnoreWhitespace, DetectMoves = DetectMoves });
        _ = ReloadAsync();
    }

    private void OnNavigatorChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        GoBackCommand.NotifyCanExecuteChanged();
        GoForwardCommand.NotifyCanExecuteChanged();
    }

    private async Task LoadAsync(RepoContext repo, CancellationToken pageToken)
    {
        loading?.Cancel();
        loading?.Dispose();
        var source = CancellationTokenSource.CreateLinkedTokenSource(pageToken);
        loading = source;
        CancellationToken token = source.Token;
        IsLoading = true;
        Error = null;
        IsFileMissing = false;
        AddedInSha = string.Empty;
        AddedInSubject = string.Empty;
        Card = null;
        StatusText = string.Empty;

        try
        {
            await ShowFileAsync(repo, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception) when (exception is GitError or BlameRevisionNotFoundException or IOException or UnauthorizedAccessException)
        {
            Error = exception.Message;
        }
        finally
        {
            if (ReferenceEquals(loading, source))
            {
                IsLoading = false;
            }
        }
    }

    private async Task ShowFileAsync(RepoContext repo, CancellationToken token)
    {
        BlameText? content = await ReadTextOrNullAsync(repo, token);
        token.ThrowIfCancellationRequested();

        if (content is null)
        {
            return;
        }

        if (content.IsBinary)
        {
            Error = BinaryText;
            return;
        }

        // A load that was superseded must never touch the map of the load that replaced it.
        var map = new BlameLineMap(content.LineCount);
        Lines = map;
        Text = content.Text;

        if (FocusLine is { } line)
        {
            ScrollToLineRequested?.Invoke(this, line);
        }

        var request = new BlameRequest(Path, Revision, new BlameOptions { IgnoreWhitespace = IgnoreWhitespace, DetectMoves = DetectMoves });

        await foreach (BlameBatch batch in blame.StreamAsync(repo, request, token))
        {
            token.ThrowIfCancellationRequested();
            map.Apply(batch.Chunks);
            StatusText = string.Format(AnnotatingFormat, map.AnnotatedCount, map.LineCount);
            AnnotationsChanged?.Invoke(this, EventArgs.Empty);
        }

        StatusText = string.Format(DoneFormat, map.LineCount);
    }

    private async Task<string> ReadBodyAsync(RepoContext repo, BlameCommit commit, CancellationToken cancellationToken)
    {
        if (bodies.TryGetValue(commit.Id, out string? known))
        {
            return known;
        }

        try
        {
            HistoryCommitDetails details = await logs.GetDetailsAsync(repo, commit.Id, cancellationToken);
            int firstBreak = details.Message.IndexOf('\n');
            string body = firstBreak < 0 ? string.Empty : details.Message[firstBreak..].Trim();
            bodies[commit.Id] = body;
            return body;
        }
        catch (Exception exception) when (exception is GitError or InvalidDataException or FormatException)
        {
            // The card opens from an async void timer handler, so a body that cannot be read is shown as text instead of escaping.
            return exception.Message;
        }
    }

    private Task OpenCommitAsync(BlameChunk chunk)
    {
        Card = null;
        return launcher.OpenCommitAsync(chunk.Commit.Id);
    }

    private async Task BlameBeforeAsync(BlameChunk chunk)
    {
        Card = null;
        await launcher.OpenBlameAsync(chunk.PreviousPath!, chunk.PreviousId!.Value.ToString(), null);
        toasts.Info(string.Format(BlameBeforeFormat, System.IO.Path.GetFileName(chunk.PreviousPath!), chunk.Commit.Id.ToShortString(ShortShaLength)));
    }

    private Task ShowDiffAsync(BlameChunk chunk)
    {
        Card = null;
        return launcher.OpenFileHistoryAsync(chunk.FilePath, chunk.Commit.Id.ToString());
    }

    private void CopySha(BlameChunk chunk)
    {
        clipboard.SetText(chunk.Commit.Id.ToString());
        toasts.Success("Commit id copied");
    }
}
