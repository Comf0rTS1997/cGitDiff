using System.Collections.Immutable;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Core.Sync;
using cGitDiff.Palette;
using cGitDiff.Shell;
using cGitDiff.Workspace;
using System.ComponentModel;

namespace cGitDiff.Tests.Shell;

/// <summary>A snapshot source the test moves by hand.</summary>
public sealed class FakeRepoMonitor : IShellRepoMonitor
{
    public event EventHandler? Changed;

    public ShellRepoSnapshot Current { get; private set; } = ShellRepoSnapshot.Empty;

    public void Set(ShellRepoSnapshot snapshot)
    {
        Current = snapshot;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Builds snapshots the way the monitor would read them from a repository.</summary>
public static class ShellSnapshots
{
    public const string FirstId = "0123456789abcdef0123456789abcdef01234567";

    public static RepoContext Repo => cGitDiff.Tests.App.FakeWorkspace.MakeRepo("app");

    public static ShellRepoSnapshot OnBranch(string branch, string? upstream, int ahead, int behind)
    {
        return new ShellRepoSnapshot(Repo, branch, upstream, ahead, behind, 0, [], State(RepoStateKind.None, 0, 0), Header("first commit"), ["origin"]);
    }

    public static ShellRepoSnapshot Detached()
    {
        return ShellRepoSnapshot.Empty with { Repo = Repo, Head = Header("first commit"), Remotes = ["origin"] };
    }

    public static ShellRepoSnapshot InProgress(RepoStateKind kind, int step, int total, params string[] conflicts)
    {
        return OnBranch("main", "origin/main", 0, 0) with { State = State(kind, step, total), ConflictPaths = conflicts, ChangeCount = conflicts.Length };
    }

    public static RepoState State(RepoStateKind kind, int step, int total)
    {
        return new RepoState(kind, false, step, total, new RepoHeadInfo("main", GitObjectId.Parse(FirstId)), "refs/heads/feature", GitObjectId.Parse(FirstId));
    }

    public static HistoryCommitHeader Header(string subject)
    {
        return new HistoryCommitHeader(GitObjectId.Parse(FirstId), [], "Ada", "ada@example.com", "Ada", "ada@example.com", 0, 0, subject);
    }
}

/// <summary>Counts how often the toast after a merge or rebase asked to undo.</summary>
public sealed class FakeOperationUndo : cGitDiff.Operations.IOperationUndo
{
    public int Calls { get; private set; }

    public Task UndoLastAsync()
    {
        Calls++;
        return Task.CompletedTask;
    }
}

public sealed class FakeSyncService : ISyncService
{
    public List<SyncFetchRequest> Fetches { get; } = [];

    public List<SyncPullRequest> Pulls { get; } = [];

    public List<SyncPushRequest> Pushes { get; } = [];

    public MergeOperationOutcome PullOutcome { get; set; } = MergeOperationOutcome.Completed;

    public Exception? FailWith { get; set; }

    /// <summary>Runs in place of the canned pull outcome, so a test can report phases and wait for Cancel.</summary>
    public Func<SyncPullRequest, CancellationToken, Task<MergeOperationOutcome>>? PullBehavior { get; set; }

    /// <summary>When true, a fetch waits until it is cancelled and then throws, like a slow one that Cancel or a closing window ends.</summary>
    public bool BlockFetchUntilCancelled { get; set; }

    public Task FetchAsync(RepoContext repo, SyncFetchRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken)
    {
        Fetches.Add(request);
        if (BlockFetchUntilCancelled)
        {
            return Task.Delay(Timeout.Infinite, cancellationToken);
        }

        return FailWith is null ? Task.CompletedTask : Task.FromException(FailWith);
    }

    public Task<MergeOperationOutcome> PullAsync(RepoContext repo, SyncPullRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken)
    {
        Pulls.Add(request);
        if (PullBehavior is not null)
        {
            return PullBehavior(request, cancellationToken);
        }

        return FailWith is null ? Task.FromResult(PullOutcome) : Task.FromException<MergeOperationOutcome>(FailWith);
    }

    public Task PushAsync(RepoContext repo, SyncPushRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken)
    {
        Pushes.Add(request);
        return FailWith is null ? Task.CompletedTask : Task.FromException(FailWith);
    }
}

public sealed class FakeMergeService : IMergeService
{
    public List<string> Calls { get; } = [];

    public MergeOperationOutcome Outcome { get; set; } = MergeOperationOutcome.Completed;

    public Task<MergeOperationOutcome> MergeAsync(RepoContext repo, string rev, MergeMode mode, CancellationToken cancellationToken) => Record($"merge {rev}");

    public Task<MergeOperationOutcome> RebaseAsync(RepoContext repo, string onto, CancellationToken cancellationToken) => Record($"rebase {onto}");

    public Task<MergeOperationOutcome> CherryPickAsync(RepoContext repo, GitObjectId commit, CancellationToken cancellationToken) => Record("cherry-pick");

    public Task<MergeOperationOutcome> RevertAsync(RepoContext repo, GitObjectId commit, CancellationToken cancellationToken) => Record("revert");

    public Task ResetAsync(RepoContext repo, string target, MergeResetMode mode, CancellationToken cancellationToken)
    {
        Calls.Add($"reset {target}");
        return Task.CompletedTask;
    }

    public Task<MergeOperationOutcome> ContinueAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken) => Record($"continue {kind}");

    public Task<MergeOperationOutcome> SkipAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken) => Record($"skip {kind}");

    public Task AbortAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken)
    {
        Calls.Add($"abort {kind}");
        return Task.CompletedTask;
    }

    private Task<MergeOperationOutcome> Record(string call)
    {
        Calls.Add(call);
        return Task.FromResult(Outcome);
    }
}

public sealed class FakeStatusService : IStatusService
{
    public StatusWorkingTree Status { get; set; } = new(new StatusBranchHeader("main", GitObjectId.Parse(ShellSnapshots.FirstId), "origin/main", 0, 0), []);

    public int Calls { get; private set; }

    /// <summary>When set, the first call waits for it and then honours cancellation, like a slow read of a large worktree.</summary>
    public TaskCompletionSource? FirstCallGate { get; set; }

    public Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, CancellationToken cancellationToken) => GetStatusAsync(repo, StatusUntrackedMode.Normal, cancellationToken);

    public Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, StatusUntrackedMode untracked, CancellationToken cancellationToken)
    {
        Calls++;
        if (Calls == 1 && FirstCallGate is { } gate)
        {
            return WaitThenAnswerAsync(gate, cancellationToken);
        }

        return Task.FromResult(Status);
    }

    private async Task<StatusWorkingTree> WaitThenAnswerAsync(TaskCompletionSource gate, CancellationToken cancellationToken)
    {
        await gate.Task.WaitAsync(cancellationToken);
        return Status;
    }
}

public sealed class FakeLogService : IHistoryLogService
{
    public HistoryCommitHeader? Header { get; set; } = ShellSnapshots.Header("first commit");

    /// <summary>When set, reading a header fails with it.</summary>
    public Exception? HeaderFailure { get; set; }

    public List<HistoryLogQuery> Queries { get; } = [];

    public HistoryCommitHeader[] SearchResult { get; set; } = [];

    public async IAsyncEnumerable<HistoryCommitBatch> StreamAsync(RepoContext repo, HistoryLogQuery query, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Queries.Add(query);
        await Task.Yield();
        yield return new HistoryCommitBatch(SearchResult, true);
    }

    public Task<HistoryCommitDetails> GetDetailsAsync(RepoContext repo, GitObjectId id, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<HistoryCommitHeader?> GetHeaderAsync(RepoContext repo, string rev, CancellationToken cancellationToken) => HeaderFailure is null ? Task.FromResult(Header) : Task.FromException<HistoryCommitHeader?>(HeaderFailure);

    public Task<IReadOnlyList<HistoryReflogEntry>> GetReflogAsync(RepoContext repo, string refName, int skip, int maxCount, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<GitObjectId?> ResolveAsync(RepoContext repo, string rev, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<bool> IsAncestorAsync(RepoContext repo, GitObjectId ancestor, GitObjectId descendant, CancellationToken cancellationToken) => throw new NotSupportedException();
}

/// <summary>Records the git requests it was given and answers each with a canned stdout.</summary>
public sealed class FakeGitClient : IGitClient, IGitClientFactory
{
    public List<GitRequest> Requests { get; } = [];

    public Func<GitRequest, string> Stdout { get; set; } = _ => string.Empty;

    public GitError? FailWith { get; set; }

    /// <summary>When true, a request waits until it is cancelled and then throws, like a long fetch that a closing window cancels.</summary>
    public bool BlockUntilCancelled { get; set; }

    /// <summary>Limits FailWith to the requests it returns true for; all requests fail when it is not set.</summary>
    public Func<GitRequest, bool>? FailWhen { get; set; }

    public IGitClient Unscoped => this;

    public IGitClient For(RepoContext repo) => this;

    public Task<GitResult> RunAsync(GitRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (BlockUntilCancelled)
        {
            return BlockAsync(cancellationToken);
        }

        if (FailWith is not null && (FailWhen?.Invoke(request) ?? true))
        {
            return Task.FromException<GitResult>(FailWith);
        }

        var bytes = System.Text.Encoding.UTF8.GetBytes(Stdout(request));
        return Task.FromResult(new GitResult(0, bytes, string.Empty, TimeSpan.Zero));
    }

    public IAsyncEnumerable<GitRecord> StreamAsync(GitRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

    private static async Task<GitResult> BlockAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException("The block ended without a cancel.");
    }
}

/// <summary>A clock the test moves by hand; timers never fire by themselves and are fired with Fire.</summary>
public sealed class ManualTimeProvider : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    public List<ManualTimer> Timers { get; } = [];

    public override DateTimeOffset GetUtcNow() => Now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(callback, state, period);
        Timers.Add(timer);
        return timer;
    }
}

public sealed class ManualTimer : ITimer
{
    private readonly TimerCallback callback;
    private readonly object? state;

    public ManualTimer(TimerCallback callback, object? state, TimeSpan period)
    {
        this.callback = callback;
        this.state = state;
        Period = period;
    }

    public TimeSpan Period { get; private set; }

    public bool IsDisposed { get; private set; }

    public void Fire() => callback(state);

    public bool Change(TimeSpan dueTime, TimeSpan period)
    {
        Period = period;
        return true;
    }

    public void Dispose() => IsDisposed = true;

    public ValueTask DisposeAsync()
    {
        IsDisposed = true;
        return ValueTask.CompletedTask;
    }
}

/// <summary>A navigator that only records where it was asked to go.</summary>
public sealed class FakeNavigator : IWorkspaceNavigator
{
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
        }

        remove
        {
        }
    }

    public List<(WorkspacePageKey Key, object? Parameter)> Visits { get; } = [];

    public WorkspacePageKey? CurrentKey => null;

    public IWorkspacePageViewModel? CurrentPage => null;

    public bool CanGoBack => false;

    public bool CanGoForward => false;

    public Task NavigateAsync(WorkspacePageKey key, object? parameter)
    {
        Visits.Add((key, parameter));
        return Task.CompletedTask;
    }

    public Task GoBackAsync() => Task.CompletedTask;

    public Task GoForwardAsync() => Task.CompletedTask;

    public Task RestoreAsync() => Task.CompletedTask;
}

/// <summary>A palette source that hands out the commands it was made with.</summary>
public sealed class FakePaletteSource : cGitDiff.Palette.IPaletteCommandSource
{
    private readonly IReadOnlyList<cGitDiff.Palette.PaletteCommand> commands;

    public FakePaletteSource(params cGitDiff.Palette.PaletteCommand[] commands)
    {
        this.commands = commands;
    }

    public IReadOnlyList<cGitDiff.Palette.PaletteCommand> GetCommands() => commands;
}
