using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Toasts;

namespace cGitDiff.History;

public sealed partial class HistoryGlobalViewModel
{
    private const RepoChangeFlags RefChanges = RepoChangeFlags.Refs | RepoChangeFlags.State | RepoChangeFlags.Config;
    private const RepoChangeFlags StatusChanges = RepoChangeFlags.WorkingTree | RepoChangeFlags.Index | RepoChangeFlags.State;
    private const double OpeningZoom = 1;
    private const string DetachedName = "HEAD (detached)";
    private const int LegendIntervalMilliseconds = 500;

    private HistoryGlobalLayout? pendingLayout;
    private long lastLegendTicks;
    private Dictionary<GitObjectId, int> stashFileCounts = [];
    private Task loadTask = Task.CompletedTask;

    /// <summary>Completes when the load in progress has ended or was cancelled; tests await it.</summary>
    public Task LoadTask => loadTask;

    /// <summary>The page became active: the map follows the repository from now on, and loads when it is the shown view.</summary>
    public void Activate()
    {
        if (isActive)
        {
            return;
        }

        isActive = true;
        workspace.RepositoryChanged += OnRepositoryChanged;
        bisect.Changed += OnBisectChanged;
        gate.ModeChanged += OnModeChanged;

        if (host.ViewKind == HistoryViewKind.Global)
        {
            Show();
        }
    }

    public void Deactivate()
    {
        if (!isActive)
        {
            return;
        }

        isActive = false;
        Replay.Quit();
        workspace.RepositoryChanged -= OnRepositoryChanged;
        bisect.Changed -= OnBisectChanged;
        gate.ModeChanged -= OnModeChanged;
        loadCancellation?.Cancel();
        searchCancellation?.Cancel();
    }

    /// <summary>The Global view is shown, first time or again: load when nothing is loaded, otherwise centre on HEAD.</summary>
    public void Show()
    {
        if (!isActive)
        {
            return;
        }

        if ((layout is not { IsComplete: true } || loadedKey != workspace.WorktreeKey) && !IsLoading)
        {
            loadTask = ReloadAsync();
            return;
        }

        SyncSelectionFromHost();
        CenterOnHead();
    }

    /// <summary>Reads everything again and swaps the picture in when the first batch is there; camera and selection stay.</summary>
    public async Task ReloadAsync()
    {
        Replay.Quit();
        loadCancellation?.Cancel();

        if (workspace.Repo is not { } repo)
        {
            SwapIn(null);
            return;
        }

        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        loadCancellation = cancellation;
        loadedKey = workspace.WorktreeKey;
        IsLoading = true;
        LoadError = null;
        StartedLoad? fresh = null;

        try
        {
            fresh = await StartLoadAsync(repo, cancellation.Token);
            await fresh.LoadTask;
            FinishLoad(fresh);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            ReleaseUnused(fresh?.Layout);
        }
        catch (Exception ex)
        {
            // Any failure of the background load must reach the user, so it is shown in the view and not left in a faulted task.
            LoadError = ex.Message;
            IsEmpty = false;
            ReleaseUnused(fresh?.Layout);
        }
        finally
        {
            if (ReferenceEquals(loadCancellation, cancellation))
            {
                IsLoading = false;
            }
        }
    }

    private async Task<StartedLoad> StartLoadAsync(RepoContext repo, CancellationToken token)
    {
        RepositoryRead read = await Task.Run(() => ReadRepositoryAsync(repo, token), token);
        repoInfo = read.Info;
        stashFileCounts = read.Stashes.FileCounts;
        var fresh = new HistoryGlobalLayout(text, read.Refs);
        pendingLayout = fresh;
        fresh.Changed += OnLayoutChanged;
        Task load = Task.Run(() => loader.LoadAsync(repo, fresh, read.Stashes, token), token);
        _ = GuardAsync(() => Task.Run(() => RefreshUncommittedAsync(repo, fresh, token), token), "Could not read the uncommitted changes");
        return new StartedLoad(fresh, load);
    }

    /// <summary>Reads refs, worktrees and stashes and builds the ref set; it runs on a pool thread so no git process starts on the UI thread.</summary>
    private async Task<RepositoryRead> ReadRepositoryAsync(RepoContext repo, CancellationToken token)
    {
        Task<HistoryRepoInfo> infoTask = infoLoader.LoadAsync(repo, token);
        Task<HistoryGlobalStashPlan> stashTask = loader.ReadStashesAsync(repo, token);
        HistoryRepoInfo info = await infoTask;
        HistoryGlobalStashPlan stashes = await stashTask;
        return new RepositoryRead(info, stashes, BuildRefSet(info, stashes.Entries));
    }

    private void FinishLoad(StartedLoad finished)
    {
        if (ReferenceEquals(pendingLayout, finished.Layout))
        {
            SwapIn(finished.Layout);
        }

        IsEmpty = finished.Layout.RowCount == 0;
        Camera.SetBounds(finished.Layout.GetBounds());

        if (bisect.IsActive)
        {
            ApplyBisectTo(finished.Layout);
        }

        ReapplySearch(finished.Layout);
        UpdateLegend();
        TryInitialCenter();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    private HistoryGlobalRefSet BuildRefSet(HistoryRepoInfo info, IReadOnlyList<Core.Stash.StashEntry> stashes)
    {
        return HistoryGlobalRefSetBuilder.Build(info.Refs.Refs, info.Refs.Tips, id => PillsOf(info.Refs, id), stashes);
    }

    private static List<HistoryGlobalPill> PillsOf(HistoryRefIndex refs, GitObjectId id)
    {
        var pills = new List<HistoryGlobalPill>();

        foreach (HistoryRefPill pill in refs.PillsOf(id))
        {
            HistoryGlobalPillKind? kind = KindOf(pill.Kind);

            if (kind is not null)
            {
                pills.Add(new HistoryGlobalPill(kind.Value, pill.Text, pill.RefName, pill.Tooltip) { SyncedRemote = pill.SyncedRemote });
            }
        }

        return pills;
    }

    private static HistoryGlobalPillKind? KindOf(HistoryRefPillKind kind)
    {
        return kind switch
        {
            HistoryRefPillKind.CurrentBranch => HistoryGlobalPillKind.CurrentBranch,
            HistoryRefPillKind.DetachedHead => HistoryGlobalPillKind.DetachedHead,
            HistoryRefPillKind.LocalBranch => HistoryGlobalPillKind.LocalBranch,
            HistoryRefPillKind.RemoteBranch => HistoryGlobalPillKind.RemoteBranch,
            HistoryRefPillKind.Tag => HistoryGlobalPillKind.Tag,
            HistoryRefPillKind.OtherWorktree => HistoryGlobalPillKind.OtherWorktree,
            _ => null,
        };
    }

    private void OnLayoutChanged(object? sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref notifyPending, 1) == 1)
        {
            return;
        }

        long sinceLast = time.GetElapsedTime(lastNotifyTicks).Ticks;
        long wait = Math.Max(0, TimeSpan.FromMilliseconds(ThrottleMilliseconds).Ticks - sinceLast);
        _ = GuardAsync(() => NotifyAfterAsync(TimeSpan.FromTicks(wait)), "Could not refresh the map");
    }

    private async Task NotifyAfterAsync(TimeSpan wait)
    {
        if (wait > TimeSpan.Zero)
        {
            await Task.Delay(wait, time);
        }

        dispatcher.Post(NotifyLayoutChanged);
    }

    private void NotifyLayoutChanged()
    {
        Volatile.Write(ref notifyPending, 0);
        lastNotifyTicks = time.GetTimestamp();

        if (pendingLayout is { RowCount: > 0 } ready)
        {
            SwapIn(ready);
        }

        if (layout is not null)
        {
            Camera.SetBounds(layout.GetBounds());
        }

        UpdateLegendWhileLoading();
        TryInitialCenter();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>While the history streams in, the legend counts are rebuilt a few times a second, not on every batch; the end of the load rebuilds them for good.</summary>
    private void UpdateLegendWhileLoading()
    {
        if (!IsLegendDue(IsLoading, Legend.Count, time.GetElapsedTime(lastLegendTicks)))
        {
            return;
        }

        lastLegendTicks = time.GetTimestamp();
        UpdateLegend();
    }

    internal static bool IsLegendDue(bool isLoading, int legendCount, TimeSpan sinceLastRebuild)
    {
        return !isLoading || legendCount == 0 || sinceLastRebuild >= TimeSpan.FromMilliseconds(LegendIntervalMilliseconds);
    }

    private void SwapIn(HistoryGlobalLayout? fresh)
    {
        HistoryGlobalLayout? old = layout;

        if (!ReferenceEquals(old, fresh))
        {
            Replay.Quit();
            Replay.DropPlan();
        }

        layout = fresh;
        pendingLayout = ReferenceEquals(pendingLayout, fresh) ? null : pendingLayout;
        OnPropertyChanged(nameof(Layout));

        if (fresh is not null)
        {
            Camera.SetBounds(fresh.GetBounds());
            RestoreSelection(fresh);
        }

        if (old is not null && !ReferenceEquals(old, fresh))
        {
            old.Changed -= OnLayoutChanged;
            old.Dispose();
        }
    }

    private void ReleaseUnused(HistoryGlobalLayout? candidate)
    {
        if (candidate is null || ReferenceEquals(candidate, layout))
        {
            return;
        }

        candidate.Changed -= OnLayoutChanged;

        if (ReferenceEquals(pendingLayout, candidate))
        {
            pendingLayout = null;
        }

        candidate.Dispose();
    }

    private void TryInitialCenter()
    {
        if (!needsInitialCenter || layout is null || layout.RowCount == 0)
        {
            return;
        }

        int head = layout.HeadRow;

        if (head >= 0 && layout.TryGetPosition(head, out double x, out double y))
        {
            Camera.CenterOn(x, y, OpeningZoom);
            needsInitialCenter = false;
            return;
        }

        if (layout.IsComplete && layout.TryGetPosition(0, out double newestX, out double newestY))
        {
            Camera.CenterOn(newestX, newestY, OpeningZoom);
            needsInitialCenter = false;
        }
    }

    /// <summary>Moves the camera to the checked-out commit at 100 %, as the Re-focus button does.</summary>
    public void CenterOnHead()
    {
        if (layout is null)
        {
            return;
        }

        if (IsReplaying)
        {
            RefocusReplay();
            return;
        }

        int row = layout.HeadRow >= 0 ? layout.HeadRow : 0;

        if (layout.TryGetPosition(row, out double x, out double y))
        {
            Camera.CenterOn(x, y, OpeningZoom);
        }
    }

    /// <summary>The user moved the map, so a late HEAD no longer pulls the camera back.</summary>
    public void MarkUserMoved()
    {
        needsInitialCenter = false;
        SuspendReplayFollow();
    }

    private async Task RefreshUncommittedAsync(RepoContext repo, HistoryGlobalLayout target, CancellationToken token)
    {
        try
        {
            StatusWorkingTree changes = await status.GetStatusAsync(repo, token);
            target.SetUncommitted(CountsOf(changes));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (GitError ex)
        {
            toasts.Warning($"Could not read the uncommitted changes: {ex.Message}");
        }
    }

    private static HistoryGlobalUncommitted CountsOf(StatusWorkingTree changes)
    {
        return new HistoryGlobalUncommitted(
            changes.Entries.Length,
            changes.Entries.Count(entry => entry.IsStaged),
            changes.Entries.Count(entry => entry.IsUnstaged),
            changes.Entries.Count(entry => entry.IsConflicted));
    }

    private void OnRepositoryChanged(object? sender, RepoChangedEventArgs e)
    {
        _ = GuardAsync(() => RefreshAfterChangeAsync(e.Flags), "Could not refresh the map");
    }

    private async Task RefreshAfterChangeAsync(RepoChangeFlags flags)
    {
        if (workspace.Repo is not { } repo || layout is not { } current)
        {
            return;
        }

        try
        {
            if ((flags & RefChanges) != 0 && await RetargetAsync(repo, current))
            {
                return;
            }

            if ((flags & StatusChanges) != 0)
            {
                await Task.Run(() => RefreshUncommittedAsync(repo, current, lifetime.Token), lifetime.Token);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
            return;
        }
        catch (GitError ex)
        {
            toasts.Warning($"Could not refresh the map: {ex.Message}");
        }
    }

    /// <summary>Re-reads the refs and recolours the map; true when the commits had to be loaded again.</summary>
    private async Task<bool> RetargetAsync(RepoContext repo, HistoryGlobalLayout current)
    {
        RepositoryRead read = await Task.Run(() => ReadRepositoryAsync(repo, lifetime.Token), lifetime.Token);
        repoInfo = read.Info;
        stashFileCounts = read.Stashes.FileCounts;
        HistoryGlobalRetarget result = await Task.Run(() => current.Retarget(read.Refs), lifetime.Token);

        if (!ReferenceEquals(current, layout))
        {
            return true;
        }

        if (result == HistoryGlobalRetarget.NeedsReload)
        {
            await ReloadAsync();
            return true;
        }

        UpdateLegend();
        return false;
    }

    private void OnBisectChanged(object? sender, EventArgs e)
    {
        dispatcher.Post(() => ApplyBisectTo(layout));
    }

    private void OnModeChanged(object? sender, EventArgs e)
    {
        dispatcher.Post(() => OnPropertyChanged(nameof(IsNormalMode)));
    }

    private void ApplyBisectTo(HistoryGlobalLayout? target)
    {
        IsBisecting = bisect.IsActive;

        if (target is null)
        {
            return;
        }

        Func<GitObjectId, bool>? inRange = bisect.IsActive ? bisect.IsInRange : null;
        Func<GitObjectId, BisectMark>? markOf = bisect.IsActive ? bisect.MarkOf : null;
        _ = GuardAsync(() => ApplyBisectAsync(target, inRange, markOf), "Could not show the bisect range");
    }

    private async Task ApplyBisectAsync(HistoryGlobalLayout target, Func<GitObjectId, bool>? inRange, Func<GitObjectId, BisectMark>? markOf)
    {
        await Task.Run(() => target.ApplyBisect(inRange, markOf));
        dispatcher.Post(UpdateLegend);
    }

    private sealed record RepositoryRead(HistoryRepoInfo Info, HistoryGlobalStashPlan Stashes, HistoryGlobalRefSet Refs);

    private sealed record StartedLoad(HistoryGlobalLayout Layout, Task LoadTask);
}
