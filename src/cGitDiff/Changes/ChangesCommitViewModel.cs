using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Commit;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Core.Sync;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Palette;
using cGitDiff.Safety;
using cGitDiff.Toasts;
using cGitDiff.Workspace;
using Wpf.Ui.Controls;

namespace cGitDiff.Changes;

/// <summary>The commit box: message, options, the split button that commits or commits and pushes, and the draft kept per worktree.</summary>
public sealed partial class ChangesCommitViewModel : ObservableObject
{
    public const int SoftSummaryLimit = 50;
    public const int HardSummaryLimit = 72;

    private const string ModeRadioGroup = "commit-mode";
    private const string DefaultRemote = "origin";
    private const string DetachedLabel = "detached HEAD";
    private const string ArrowMenuHint = "The arrow menu changes what this button does.";
    private const int ShortIdLength = 7;
    private const string OtherPushFailureFormat = "The push failed: {0}";
    private const string NothingStagedMessage = "Stage changes to commit them.";

    private readonly IWorkspace workspace;
    private readonly ICommitService commits;
    private readonly ISyncService sync;
    private readonly IRepoRefService refService;
    private readonly IOperationRunner runner;
    private readonly ISafetyGuard safety;
    private readonly IToastService toasts;
    private readonly ChangesStateStore state;
    private readonly ChangesOperations operations;
    private readonly ChangesCommitUndo undo;
    private string draftSummary = string.Empty;
    private string draftDescription = string.Empty;
    private int changedFileCount;
    private readonly string? worktreeKey;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryCounter), nameof(SummaryLevel))]
    private string summary = string.Empty;

    [ObservableProperty]
    private bool showsSummaryRequired;

    [ObservableProperty]
    private string description = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    private bool isAmend;

    [ObservableProperty]
    private bool signOff;

    [ObservableProperty]
    private bool noVerify;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(IsProtectedBranch), nameof(SummaryPlaceholder))]
    private string? branchName;

    [ObservableProperty]
    private int stagedCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisabledReason), nameof(ToolTipText))]
    [NotifyCanExecuteChangedFor(nameof(CommitCommand))]
    private int conflictCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisabledReason), nameof(ToolTipText))]
    [NotifyCanExecuteChangedFor(nameof(CommitCommand))]
    private bool isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MessageLabel))]
    private bool isMerging;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(ButtonIcon), nameof(ToolTipText))]
    private ChangesCommitMode mode;

    public ChangesCommitViewModel(
        IWorkspace workspace,
        ICommitService commits,
        ISyncService sync,
        IRepoRefService refService,
        IOperationRunner runner,
        ISafetyGuard safety,
        IToastService toasts,
        ChangesStateStore state,
        ChangesOperations operations,
        ChangesCommitUndo undo)
    {
        this.workspace = workspace;
        this.commits = commits;
        this.sync = sync;
        this.refService = refService;
        this.runner = runner;
        this.safety = safety;
        this.toasts = toasts;
        this.state = state;
        this.operations = operations;
        this.undo = undo;
        mode = state.CommitMode;
        worktreeKey = state.CurrentKey;
    }

    /// <summary>Raised when Commit is pressed with no summary, so the view moves the caret to the Summary box.</summary>
    public event EventHandler? SummaryFocusRequested;

    public string SummaryRequiredHint => "A summary is required to commit.";

    public string SummaryCounter => $"{Summary.Length}/{HardSummaryLimit}";

    public ChangesSummaryLevel SummaryLevel => Summary.Length > HardSummaryLimit
        ? ChangesSummaryLevel.Over
        : Summary.Length > SoftSummaryLimit ? ChangesSummaryLevel.Long : ChangesSummaryLevel.Fine;

    public string MessageLabel => IsMerging ? "Merge commit message" : "Summary";

    public string SummaryPlaceholder => BranchName is null ? "Summary \u2014 HEAD is detached" : "Summary (required)";

    public bool IsProtectedBranch => BranchName is { } branch && safety.IsProtectedBranch(branch);

    public string ButtonText => ButtonTextFor(Mode, IsAmend, BranchName);

    public SymbolRegular ButtonIcon => Mode == ChangesCommitMode.CommitAndPush ? SymbolRegular.ArrowUpload24 : SymbolRegular.Checkmark24;

    public bool CanCommit => DisabledReason is null;

    public string? DisabledReason
    {
        get
        {
            if (IsBusy)
            {
                return "A commit is in progress.";
            }

            if (ConflictCount > 0)
            {
                return "Resolve the conflicts before committing.";
            }

            return null;
        }
    }

    public string ToolTipText => DisabledReason
        ?? $"{PaletteShortcuts.ToolTip(Mode == ChangesCommitMode.CommitAndPush ? "Commit and push" : "Commit", PaletteShortcut.Commit)}. {ArrowMenuHint}";

    public static string ButtonTextFor(ChangesCommitMode mode, bool amend, string? branch)
    {
        bool push = mode == ChangesCommitMode.CommitAndPush;

        if (amend)
        {
            return push ? "Amend and push" : "Amend last commit";
        }

        string target = branch ?? DetachedLabel;
        return push ? $"Commit and push to {target}" : $"Commit to {target}";
    }

    /// <summary>Restores the saved draft, or the message git prepared for a merge, when the page opens.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        ChangesViewState saved = state.ViewOf(worktreeKey);
        Summary = saved.Summary;
        Description = saved.Description;
        SignOff = saved.SignOff;
        NoVerify = saved.NoVerify;
        Mode = state.CommitMode;

        if (workspace.Repo is not { } repo || !string.IsNullOrWhiteSpace(Summary))
        {
            return;
        }

        string? pending = await commits.GetPendingMessageAsync(repo, cancellationToken);

        if (pending is not null)
        {
            (Summary, Description) = ChangesCommitMessage.Split(pending);
        }
    }

    /// <summary>Takes the counts and the branch of a fresh status.</summary>
    public void ApplyStatus(StatusBranchHeader header, ChangesCounts counts, bool isMerging)
    {
        BranchName = header.Branch;
        StagedCount = counts.Staged;
        ConflictCount = counts.Conflicts;
        changedFileCount = counts.Staged + counts.Unstaged;
        IsMerging = isMerging;
        StashAllCommand.NotifyCanExecuteChanged();
    }

    public void SaveDraft()
    {
        string savedSummary = IsAmend ? draftSummary : Summary;
        string savedDescription = IsAmend ? draftDescription : Description;
        state.UpdateView(worktreeKey, view => view with { Summary = savedSummary, Description = savedDescription, SignOff = SignOff, NoVerify = NoVerify });
    }

    public IReadOnlyList<MenuItemModel> BuildMenu()
    {
        return
        [
            new MenuItemModel { Header = "Commit button", IsHeading = true },
            ModeItem("Commit", ChangesCommitMode.Commit),
            ModeItem("Commit and push", ChangesCommitMode.CommitAndPush),
            MenuItemModel.Separator(),
            new MenuItemModel { Header = "Amend last commit", Icon = SymbolRegular.Edit24, IsChecked = IsAmend, Command = ToggleAmendCommand },
            MenuItemModel.Separator(),
            new MenuItemModel
            {
                Header = "Stash all",
                Icon = SymbolRegular.Archive24,
                Command = StashAllCommand,
                IsEnabled = changedFileCount > 0,
                DisabledReason = "There are no changes to stash.",
            },
        ];
    }

    [RelayCommand]
    private void SetMode(ChangesCommitMode newMode)
    {
        state.SetCommitMode(newMode);
        Mode = newMode;
    }

    [RelayCommand]
    private async Task ToggleAmendAsync()
    {
        if (IsAmend)
        {
            IsAmend = false;
            Summary = draftSummary;
            Description = draftDescription;
            return;
        }

        if (workspace.Repo is not { } repo)
        {
            return;
        }

        string? last;

        try
        {
            last = await commits.GetLastCommitMessageAsync(repo, CancellationToken.None);
        }
        catch (GitError exception)
        {
            toasts.Error($"The last commit message could not be read: {exception.Message}");
            OnPropertyChanged(nameof(IsAmend));
            return;
        }

        if (last is null)
        {
            toasts.Info("There is no commit to amend yet.");
            OnPropertyChanged(nameof(IsAmend));
            return;
        }

        draftSummary = Summary;
        draftDescription = Description;
        IsAmend = true;
        (Summary, Description) = ChangesCommitMessage.Split(last);
    }

    [RelayCommand]
    private Task StashAllAsync()
    {
        return operations.StashAllAsync();
    }

    [RelayCommand(CanExecute = nameof(CanCommit))]
    private async Task CommitAsync()
    {
        if (!HasWhatCommitNeeds() || workspace.Repo is not { } repo || !await ConfirmProtectedBranchAsync())
        {
            return;
        }

        IsBusy = true;

        try
        {
            string message = ChangesCommitMessage.Compose(Summary, Description);
            var request = new CommitRequest(message, IsAmend, SignOff, NoVerify);
            string label = IsAmend ? "Amend" : "Commit";
            OperationRunResult<CommitResult> result = await runner.RunAsync(
                new OperationRequest<CommitResult>(label, (_, ct) => commits.CommitAsync(repo, request, ct), RepoChangeFlags.All));

            if (!result.IsSuccess)
            {
                return;
            }

            AfterCommit(repo, result.Value!);

            if (Mode == ChangesCommitMode.CommitAndPush)
            {
                await PushAfterCommitAsync(repo);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private Task<bool> ConfirmProtectedBranchAsync()
    {
        if (BranchName is not { } branch)
        {
            return Task.FromResult(true);
        }

        string action = IsAmend ? "rewrite its last commit" : Mode == ChangesCommitMode.CommitAndPush ? "commit and push to it" : "commit to it";
        return safety.ConfirmProtectedBranchAsync(branch, action);
    }

    private bool HasWhatCommitNeeds()
    {
        if (string.IsNullOrWhiteSpace(Summary))
        {
            ShowsSummaryRequired = true;
            SummaryFocusRequested?.Invoke(this, EventArgs.Empty);
            return false;
        }

        if (!IsAmend && StagedCount == 0)
        {
            toasts.Info(NothingStagedMessage);
            return false;
        }

        return true;
    }

    partial void OnSummaryChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            ShowsSummaryRequired = false;
        }
    }

    private void AfterCommit(RepoContext repo, CommitResult result)
    {
        IsAmend = false;
        draftSummary = string.Empty;
        draftDescription = string.Empty;
        Summary = string.Empty;
        Description = string.Empty;
        SaveDraft();
        string text = $"Committed {result.Id.ToShortString(ShortIdLength)}: {result.Summary}";

        // A pushed commit is already on the remote, so only a local commit offers to be undone.
        if (Mode == ChangesCommitMode.Commit)
        {
            toasts.Show(ToastKind.Success, text, undo.ActionFor(repo, result.Id));
            return;
        }

        toasts.Success(text);
    }

    private async Task PushAfterCommitAsync(RepoContext repo)
    {
        if (BranchName is not { } branch)
        {
            toasts.Warning("Committed. HEAD is detached, so there is no branch to push.");
            return;
        }

        OperationRunResult<ChangesPushOutcome> result = await runner.RunAsync(
            new OperationRequest<ChangesPushOutcome>($"Push {branch}", (progress, ct) => PushAsync(repo, branch, progress, ct), RepoChangeFlags.Refs));

        if (result.IsSuccess && result.Value == ChangesPushOutcome.NoRemote)
        {
            toasts.Warning("Committed. There is no remote to push to.");
        }
        else if (result.IsSuccess)
        {
            toasts.Success($"Pushed {branch}");
        }
        else if (result.Error is GitError error)
        {
            toasts.Warning($"Your commit is saved. {PushFailureMessage(error)}");
        }
    }

    private async Task<ChangesPushOutcome> PushAsync(RepoContext repo, string branch, IProgress<GitProgress> progress, CancellationToken cancellationToken)
    {
        RepoRefs refs = await refService.GetRefsAsync(repo, cancellationToken);
        LocalBranchInfo? local = refs.Branches.FirstOrDefault(candidate => candidate.Name == branch);
        string? remote = RemoteFor(refs, local);

        if (remote is null)
        {
            return ChangesPushOutcome.NoRemote;
        }

        var request = new SyncPushRequest(remote, branch, local?.HasUpstream != true, false, false) { Destination = SyncPushDestination.For(branch, local?.Upstream, remote) };
        await sync.PushAsync(repo, request, progress, cancellationToken);
        return ChangesPushOutcome.Pushed;
    }

    private static string? RemoteFor(RepoRefs refs, LocalBranchInfo? local)
    {
        if (local?.Upstream is { } upstream && refs.RemoteBranches.FirstOrDefault(remote => remote.Name == upstream) is { } tracked)
        {
            return tracked.Remote;
        }

        List<string> remotes = [.. refs.RemoteBranches.Select(remote => remote.Remote).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return remotes.Contains(DefaultRemote) ? DefaultRemote : remotes.FirstOrDefault();
    }

    private static string PushFailureMessage(GitError error)
    {
        return SyncPushRejection.TryParse(error, out SyncPushRejection? rejection) ? rejection.Message : string.Format(OtherPushFailureFormat, error.Message);
    }

    private MenuItemModel ModeItem(string header, ChangesCommitMode itemMode)
    {
        return new MenuItemModel
        {
            Header = header,
            RadioGroup = ModeRadioGroup,
            IsChecked = Mode == itemMode,
            Command = SetModeCommand,
            CommandParameter = itemMode,
        };
    }
}

/// <summary>How full the summary line is, which colours its counter.</summary>
public enum ChangesSummaryLevel
{
    Fine,
    Long,
    Over,
}

/// <summary>What the push after a commit did.</summary>
public enum ChangesPushOutcome
{
    Pushed,
    NoRemote,
}
