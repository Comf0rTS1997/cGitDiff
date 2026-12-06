using System.IO;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Shell;

/// <summary>One per window; reads status, state, HEAD and remotes whenever the workspace changes and supersedes a read still running.</summary>
public sealed class ShellRepoMonitor : IShellRepoMonitor, IDisposable
{
    private const string RemoteCommand = "remote";
    private const string ReadFailedFormat = "The repository state could not be read: {0}";
    private const string HeadRevision = "HEAD";
    private const string LockFileName = "locked";

    private readonly IWorkspace workspace;
    private readonly IStatusService status;
    private readonly RepoStateReader stateReader;
    private readonly RepoOperationReader operationReader;
    private readonly IHistoryLogService log;
    private readonly IGitClientFactory clients;
    private readonly IToastService toasts;
    private CancellationTokenSource? refresh;
    private string? lastError;
    private RepoChangeFlags pendingFlags;
    private bool pendingFocus;

    public ShellRepoMonitor(
        IWorkspace workspace,
        IStatusService status,
        RepoStateReader stateReader,
        RepoOperationReader operationReader,
        IHistoryLogService log,
        IGitClientFactory clients,
        IToastService toasts)
    {
        this.workspace = workspace;
        this.status = status;
        this.stateReader = stateReader;
        this.operationReader = operationReader;
        this.log = log;
        this.clients = clients;
        this.toasts = toasts;
        Current = ShellRepoSnapshot.Empty;
        workspace.FocusChanged += OnFocusChanged;
        workspace.RepositoryChanged += OnRepositoryChanged;
    }

    public event EventHandler? Changed;

    public ShellRepoSnapshot Current { get; private set; }

    public void Dispose()
    {
        workspace.FocusChanged -= OnFocusChanged;
        workspace.RepositoryChanged -= OnRepositoryChanged;
        Cancel();
    }

    private void OnFocusChanged(object? sender, EventArgs e)
    {
        if (workspace.Repo is null)
        {
            Cancel();
            Publish(ShellRepoSnapshot.Empty);
            return;
        }

        _ = RefreshAsync(RepoChangeFlags.All, true);
    }

    private void OnRepositoryChanged(object? sender, RepoChangedEventArgs e)
    {
        _ = RefreshAsync(e.Flags, false);
    }

    private void Cancel()
    {
        refresh?.Cancel();
        refresh?.Dispose();
        refresh = null;
    }

    private async Task RefreshAsync(RepoChangeFlags flags, bool focusChanged)
    {
        var repo = workspace.Repo;
        if (repo is null)
        {
            return;
        }

        // What a superseded or failed read left undone is read by the next one, or the head and remotes could stay empty.
        pendingFlags |= flags;
        pendingFocus |= focusChanged;
        Cancel();
        var source = new CancellationTokenSource();
        refresh = source;
        try
        {
            var snapshot = await ReadAsync(repo, pendingFlags, pendingFocus, source.Token);
            if (!source.IsCancellationRequested)
            {
                lastError = null;
                pendingFlags = RepoChangeFlags.None;
                pendingFocus = false;
                Publish(snapshot);
            }
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error) when (error is GitError or IOException or UnauthorizedAccessException)
        {
            // The old snapshot stays; the message is shown once per distinct failure and the command stays in the git log.
            ReportOnce(error.Message);
        }
    }

    private async Task<ShellRepoSnapshot> ReadAsync(RepoContext repo, RepoChangeFlags flags, bool focusChanged, CancellationToken cancellationToken)
    {
        var sameRepo = Current.Repo is not null && Current.Repo.Equals(repo);
        var current = sameRepo ? Current : ShellRepoSnapshot.Empty;
        var statusTask = status.GetStatusAsync(repo, StatusUntrackedMode.Normal, cancellationToken);
        var stateTask = stateReader.ReadAsync(repo, cancellationToken);
        var headTask = !sameRepo || NeedsHead(flags, focusChanged) ? ReadHeadAsync(repo, cancellationToken) : Task.FromResult(current.Head);
        var remotesTask = !sameRepo || NeedsRemotes(flags, focusChanged) ? ReadRemotesAsync(repo, cancellationToken) : Task.FromResult(current.Remotes);
        var lockTask = ReadLockReasonAsync(repo, cancellationToken);

        // All five are awaited together, so a failure of one never leaves another faulted and unobserved.
        await Task.WhenAll(statusTask, stateTask, headTask, remotesTask, lockTask);
        var lockReason = await lockTask;
        var working = await statusTask;
        var state = await stateTask;
        var operation = await ReadOperationAsync(repo, state, cancellationToken);
        var conflicts = working.Entries.Where(entry => entry.IsConflicted).Select(entry => entry.Path).ToList();
        var header = working.Header;
        return new ShellRepoSnapshot(repo, header.Branch, header.Upstream, header.Ahead, header.Behind, working.Entries.Length, conflicts, state, await headTask, await remotesTask)
        {
            UpstreamGone = header.UpstreamGone,
            Operation = operation,
            IsLocked = lockReason is not null,
            LockReason = lockReason ?? string.Empty,
        };
    }

    // The reader opens files, so it starts on a pool thread and the UI thread only awaits the answer.
    private Task<RepoOperationDetails> ReadOperationAsync(RepoContext repo, RepoState state, CancellationToken cancellationToken)
    {
        if (!state.IsInProgress)
        {
            return Task.FromResult(RepoOperationDetails.None);
        }

        return Task.Run(() => operationReader.ReadAsync(repo, state, cancellationToken), cancellationToken);
    }

    // Git keeps a lock as a file in the worktree's own git directory, so no command is needed to see it; the main worktree cannot be locked.
    private static async Task<string?> ReadLockReasonAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        var file = Path.Combine(repo.GitDir, LockFileName);
        if (repo.IsMainWorktree || !File.Exists(file))
        {
            return null;
        }

        return (await File.ReadAllTextAsync(file, cancellationToken)).Trim();
    }

    private static bool NeedsHead(RepoChangeFlags flags, bool focusChanged)
    {
        return focusChanged || (flags & (RepoChangeFlags.Refs | RepoChangeFlags.State)) != 0;
    }

    private static bool NeedsRemotes(RepoChangeFlags flags, bool focusChanged)
    {
        return focusChanged || (flags & RepoChangeFlags.Config) != 0;
    }

    private Task<HistoryCommitHeader?> ReadHeadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return log.GetHeaderAsync(repo, HeadRevision, cancellationToken);
    }

    private async Task<IReadOnlyList<string>> ReadRemotesAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        var result = await clients.For(repo).RunAsync(repo.ReadRequest(RemoteCommand), cancellationToken);
        return result.StdoutText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private void Publish(ShellRepoSnapshot snapshot)
    {
        Current = snapshot;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void ReportOnce(string message)
    {
        if (message == lastError)
        {
            return;
        }

        lastError = message;
        toasts.Warning(string.Format(ReadFailedFormat, message));
    }
}
