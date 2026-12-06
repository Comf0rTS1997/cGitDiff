using System.Collections.Concurrent;
using System.IO;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Picker;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Worktree;

/// <summary>Keeps the worktree list and a lightly polled change count and state per worktree, for the picker rows and its badge.</summary>
public sealed class WorktreeActivityMonitor : IDisposable
{
    private const int MaxParallelReads = 4;

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    private readonly IWorkspace workspace;
    private readonly IRepoWorktreeReader reader;
    private readonly IStatusWorktreeCounter counter;
    private readonly RepoLocator locator;
    private readonly RepoStateReader states;
    private readonly IToastService toasts;
    private readonly TimeProvider time;
    private readonly ConcurrentDictionary<string, RepoContext> contexts = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyDictionary<string, WorktreeActivity> activity = new Dictionary<string, WorktreeActivity>();
    private CancellationTokenSource? polling;

    public WorktreeActivityMonitor(
        IWorkspace workspace,
        IRepoWorktreeReader reader,
        IStatusWorktreeCounter counter,
        RepoLocator locator,
        RepoStateReader states,
        IToastService toasts,
        TimeProvider time)
    {
        this.workspace = workspace;
        this.reader = reader;
        this.counter = counter;
        this.locator = locator;
        this.states = states;
        this.toasts = toasts;
        this.time = time;
        workspace.FocusChanged += OnFocusChanged;
        RestartPolling();
    }

    public event EventHandler? Changed;

    public IReadOnlyList<RepoWorktreeInfo> Worktrees { get; private set; } = [];

    /// <summary>How many worktrees other than the focused one have changes or an unfinished operation.</summary>
    public int OtherBusyCount { get; private set; }

    public WorktreeActivity? Find(string path)
    {
        return activity.TryGetValue(WorkspaceKeys.ForWorktree(path), out var found) ? found : null;
    }

    /// <summary>Reads the list and the activity of every worktree that has a folder; the focused one only when asked.</summary>
    public async Task RefreshAsync(bool includeFocused, CancellationToken cancellationToken)
    {
        var repo = workspace.Repo;
        if (repo is null)
        {
            Publish([], new Dictionary<string, WorktreeActivity>());
            return;
        }

        var list = await reader.ListAsync(repo, cancellationToken);
        var focusedKey = WorkspaceKeys.ForWorktree(repo.WorktreeRoot);
        var present = list.Where(info => info.FolderExists && !info.IsBare).ToList();
        var readable = present.Where(info => includeFocused || WorkspaceKeys.ForWorktree(info.Path) != focusedKey).ToList();
        var fresh = await ReadAllAsync(readable, cancellationToken);
        var presentKeys = present.Select(info => WorkspaceKeys.ForWorktree(info.Path)).ToHashSet(StringComparer.Ordinal);
        var merged = activity.Where(entry => presentKeys.Contains(entry.Key)).ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
        foreach (var entry in fresh)
        {
            merged[entry.Key] = entry.Value;
        }

        Publish(list, merged);
    }

    public void Dispose()
    {
        workspace.FocusChanged -= OnFocusChanged;
        StopPolling();
    }

    private async Task<Dictionary<string, WorktreeActivity>> ReadAllAsync(IReadOnlyList<RepoWorktreeInfo> infos, CancellationToken cancellationToken)
    {
        using var gate = new SemaphoreSlim(MaxParallelReads);
        var reads = infos.Select(info => ReadOneAsync(info, gate, cancellationToken)).ToList();
        var results = await Task.WhenAll(reads);
        return results.ToDictionary(result => result.Key, result => result.Activity, StringComparer.Ordinal);
    }

    private async Task<(string Key, WorktreeActivity Activity)> ReadOneAsync(RepoWorktreeInfo info, SemaphoreSlim gate, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var counts = await counter.CountAsync(info.Path, cancellationToken);
            var state = await states.ReadAsync(await ContextOfAsync(info.Path, cancellationToken), cancellationToken);
            return (WorkspaceKeys.ForWorktree(info.Path), new WorktreeActivity(counts.Staged + counts.Unstaged + counts.Conflicted, state.Kind, null));
        }
        catch (Exception exception) when (exception is GitError or IOException)
        {
            return (WorkspaceKeys.ForWorktree(info.Path), new WorktreeActivity(0, RepoStateKind.None, exception.Message));
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<RepoContext> ContextOfAsync(string path, CancellationToken cancellationToken)
    {
        if (contexts.TryGetValue(path, out var known))
        {
            return known;
        }

        var opened = await locator.OpenAsync(path, cancellationToken);
        contexts[path] = opened;
        return opened;
    }

    private void Publish(IReadOnlyList<RepoWorktreeInfo> list, IReadOnlyDictionary<string, WorktreeActivity> latest)
    {
        var focusedKey = workspace.Repo is null ? null : WorkspaceKeys.ForWorktree(workspace.Repo.WorktreeRoot);
        Worktrees = list;
        activity = latest;
        OtherBusyCount = latest.Count(entry => entry.Key != focusedKey && entry.Value.IsBusy);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnFocusChanged(object? sender, EventArgs e)
    {
        contexts.Clear();
        Publish([], new Dictionary<string, WorktreeActivity>());
        RestartPolling();
    }

    private void RestartPolling()
    {
        StopPolling();
        if (workspace.Repo is null)
        {
            return;
        }

        var source = new CancellationTokenSource();
        polling = source;
        _ = PollAsync(source.Token);
    }

    private void StopPolling()
    {
        polling?.Cancel();
        polling?.Dispose();
        polling = null;
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(PollInterval, time);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                await PickerBackgroundWork.RunAsync(() => RefreshAsync(false, cancellationToken), toasts);
            }
        }
        catch (OperationCanceledException)
        {
            // Polling stops with the focus change or the window, so there is nothing to report.
            return;
        }
    }
}
