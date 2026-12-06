using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.AppModes;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.History;
using cGitDiff.Operations;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Bisect;

/// <summary>One per window; keeps the session and the app mode in step with the repository and runs the start, mark and end actions.</summary>
public sealed partial class BisectController : IDisposable
{
    private const RepoChangeFlags StateChanges = RepoChangeFlags.Refs | RepoChangeFlags.State;
    private const string ReadFailedFormat = "Could not read the bisect state: {0}";

    private readonly IBisectService service;
    private readonly BisectSession session;
    private readonly IAppModeGate gate;
    private readonly IWorkspace workspace;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;
    private readonly IWorkspaceNavigator navigator;
    private readonly IHistoryLogService logs;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? refresh;
    private RepoContext? bisectRepo;
    private int busy;

    public BisectController(
        IBisectService service,
        BisectSession session,
        IAppModeGate gate,
        IWorkspace workspace,
        IOperationRunner runner,
        IDialogService dialogs,
        IToastService toasts,
        IWorkspaceNavigator navigator,
        IHistoryLogService logs)
    {
        this.service = service;
        this.session = session;
        this.gate = gate;
        this.workspace = workspace;
        this.runner = runner;
        this.dialogs = dialogs;
        this.toasts = toasts;
        this.navigator = navigator;
        this.logs = logs;
        StartCommand = new AsyncRelayCommand(StartFromSelectionAsync, () => CanStart);
        GoodCommand = new AsyncRelayCommand(() => MarkAsync(BisectVerdict.Good, null), () => CanMark);
        BadCommand = new AsyncRelayCommand(() => MarkAsync(BisectVerdict.Bad, null), () => CanMark);
        SkipCommand = new AsyncRelayCommand(() => MarkAsync(BisectVerdict.Skip, null), () => CanMark);
        EndCommand = new AsyncRelayCommand(EndAsync, () => IsActive);
        ShowCommand = new AsyncRelayCommand(ShowFocusAsync, () => IsActive);
        session.Changed += OnSessionChanged;
        workspace.FocusChanged += OnFocusChanged;
        workspace.RepositoryChanged += OnRepositoryChanged;

        if (workspace.Repo is not null)
        {
            _ = RefreshAsync();
        }
    }

    public IAsyncRelayCommand StartCommand { get; }

    public IAsyncRelayCommand GoodCommand { get; }

    public IAsyncRelayCommand BadCommand { get; }

    public IAsyncRelayCommand SkipCommand { get; }

    public IAsyncRelayCommand EndCommand { get; }

    public IAsyncRelayCommand ShowCommand { get; }

    public BisectState? State => session.State;

    public bool IsActive => session.IsActive;

    public bool CanMark => session.State is { IsTesting: true };

    public bool CanStart => gate.IsNormal && workspace.Repo is not null;

    public void Dispose()
    {
        session.Changed -= OnSessionChanged;
        workspace.FocusChanged -= OnFocusChanged;
        workspace.RepositoryChanged -= OnRepositoryChanged;
        refresh?.Cancel();
        refresh?.Dispose();
        lifetime.Cancel();
        lifetime.Dispose();
    }

    /// <summary>Selects the commit in History, going there first when another page is showing.</summary>
    public async Task ShowCommitAsync(GitObjectId id)
    {
        if (navigator.CurrentPage is not HistoryViewModel)
        {
            await navigator.NavigateAsync(WorkspacePageKeys.History, new HistoryPageRequest(id, null));
        }

        if (navigator.CurrentPage is HistoryViewModel history)
        {
            await history.GoToCommitAsync(id);
        }
    }

    /// <summary>Reads the state from the repository and applies it; called when the focus or the refs change, and on open.</summary>
    public async Task RefreshAsync()
    {
        refresh?.Cancel();
        refresh?.Dispose();
        var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        refresh = source;

        try
        {
            RepoContext? repo = workspace.Repo;
            BisectState? state = repo is null ? null : await service.ReadAsync(repo, source.Token);

            if (!source.IsCancellationRequested)
            {
                await ApplyReadAsync(repo, state);
            }
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error) when (error is GitError or IOException)
        {
            toasts.Error(string.Format(CultureInfo.InvariantCulture, ReadFailedFormat, error.Message));
        }
    }

    private async Task ApplyReadAsync(RepoContext? repo, BisectState? state)
    {
        bool wasActive = session.IsActive;
        bool endedOutside = wasActive && state is null && repo is not null && repo.Equals(bisectRepo);
        Apply(state);

        if (!wasActive && state is not null)
        {
            await ShowCommitAsync(state.Focus);
        }
        else if (endedOutside)
        {
            await RestoreAfterOutsideEndAsync(repo!);
        }
    }

    private void Apply(BisectState? state)
    {
        session.Apply(state);
        bisectRepo = state is null ? null : workspace.Repo;
        gate.SetMode(state is null ? AppMode.Normal : AppMode.Bisect);
        NotifyCommands();
    }

    private async Task<OperationRunResult<T>> RunAsync<T>(OperationRequest<T> request)
    {
        busy++;

        try
        {
            return await runner.RunAsync(request);
        }
        finally
        {
            busy--;
        }
    }

    private Task ShowFocusAsync()
    {
        return session.State is { } state ? ShowCommitAsync(state.Focus) : Task.CompletedTask;
    }

    private void NotifyCommands()
    {
        StartCommand.NotifyCanExecuteChanged();
        GoodCommand.NotifyCanExecuteChanged();
        BadCommand.NotifyCanExecuteChanged();
        SkipCommand.NotifyCanExecuteChanged();
        EndCommand.NotifyCanExecuteChanged();
        ShowCommand.NotifyCanExecuteChanged();
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        NotifyCommands();
    }

    private void OnFocusChanged(object? sender, EventArgs e)
    {
        NotifyCommands();
        _ = RefreshAsync();
    }

    private void OnRepositoryChanged(object? sender, RepoChangedEventArgs e)
    {
        if (busy == 0 && (e.Flags & StateChanges) != 0)
        {
            _ = RefreshAsync();
        }
    }
}
