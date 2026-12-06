using System.IO;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Toasts;

namespace cGitDiff.History;

public sealed partial class HistoryViewModel
{
    private const RepoChangeFlags RefChanges = RepoChangeFlags.Refs | RepoChangeFlags.State | RepoChangeFlags.Config;
    private const RepoChangeFlags StatusChanges = RepoChangeFlags.WorkingTree | RepoChangeFlags.Index | RepoChangeFlags.State;

    /// <summary>Starts a fresh load of the log; completes when the first page is on screen, while the rest streams on.</summary>
    public Task ReloadAsync()
    {
        searchDelay?.Cancel();
        reloadCancellation?.Cancel();
        reloadCancellation?.Dispose();
        session?.Cancel();
        GoToTarget goTo = TakePendingGoTo();
        int generation = Interlocked.Increment(ref loadGeneration);

        if (workspace.Repo is not { } repo)
        {
            ResetRows();
            return Task.CompletedTask;
        }

        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        reloadCancellation = cancellation;
        var firstPage = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        loadTask = RunLoadAsync(repo, cancellation.Token, firstPage, goTo, generation);
        return firstPage.Task;
    }

    /// <summary>Asks the running load to have this row ready, plus a margin, for the scroll position of the view.</summary>
    public void NotifyViewport(int lastVisibleRow)
    {
        session?.RequestRows(Rows.CommitOfRow(lastVisibleRow));
    }

    private async Task RunLoadAsync(RepoContext repo, CancellationToken token, TaskCompletionSource firstPage, GoToTarget goTo, int generation)
    {
        IsLoading = true;
        LoadError = null;

        try
        {
            await LoadCoreAsync(repo, token, firstPage, goTo, generation);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (GitError ex)
        {
            IsEmpty = session?.Store.Count is null or 0 && repoInfo.Refs.HeadId.IsEmpty;
            LoadError = IsEmpty ? null : ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or FormatException)
        {
            LoadError = ex.Message;
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsLoading = false;
            }

            firstPage.TrySetResult();
        }
    }

    private async Task LoadCoreAsync(RepoContext repo, CancellationToken token, TaskCompletionSource firstPage, GoToTarget goTo, int generation)
    {
        Task<HistoryRepoInfo> infoTask = infoLoader.LoadAsync(repo, token);
        (HistorySearch search, GitObjectId? foundCommit) = await ResolveSearchAsync(repo, token);
        GoToTarget target = foundCommit is { } found ? new GoToTarget(found, true) : goTo;
        bool allRefs = EffectiveScope == HistoryScopeKind.AllRefs;
        HistoryLogQuery query = search.Apply(new HistoryLogQuery { Scope = allRefs ? HistoryLogScope.AllRefs : HistoryLogScope.Head, Refs = allRefs ? ExtraTipRefs() : [] }, AuthorFilter());
        IsFiltered = query.IsFiltered;
        var options = new HistoryGraphLayoutOptions { Mode = query.IsFiltered ? HistoryGraphLayoutMode.Flat : HistoryGraphLayoutMode.Lanes, MaxLanes = MaxGraphLanes };
        var local = new HistoryLoadSession(options, token);
        StartSession(local, generation, token);

        Task pump = local.PumpAsync(logs.StreamAsync(repo, query, local.Token), (first, added) => OnAppended(local, first, added, firstPage, target));
        await ApplyInfoAsync(infoTask, local);
        _ = RefreshUncommittedAsync(repo, local.Token);
        await pump;
        FinishLoad(local);
    }

    private async Task<(HistorySearch Search, GitObjectId? Commit)> ResolveSearchAsync(RepoContext repo, CancellationToken token)
    {
        HistorySearch search = HistorySearch.Parse(SearchText, UsePickaxe);

        if (search.CommitIdText is null)
        {
            return (search, null);
        }

        GitObjectId? found = await logs.ResolveAsync(repo, search.CommitIdText, token);
        return found is null ? (search, null) : (HistorySearch.None, found);
    }

    private string? AuthorFilter()
    {
        return SelectedAuthor == AnyAuthorText ? null : SelectedAuthor;
    }

    // A load that was superseded while it waited must not replace the session of the load that took over.
    private void StartSession(HistoryLoadSession local, int generation, CancellationToken token)
    {
        HistoryLoadSession? previous;

        lock (sessionGate)
        {
            if (generation != Volatile.Read(ref loadGeneration) || token.IsCancellationRequested)
            {
                local.Dispose();
                throw new OperationCanceledException(token);
            }

            previous = session;
            session = local;
            rowContext = new HistoryRowContext(local.Store, local.Layout, repoInfo.Refs, time, bisect);
            Rows.Reset(rowContext);
            selectedCommit = HistoryRowViewModel.NoCommit;
            comparedCommit = HistoryRowViewModel.NoCommit;
            GraphLaneCount = 1;
            authorKeysSeen = 0;
            IsEmpty = false;
            StatusText = "Loading…";
        }

        previous?.Dispose();
    }

    private void OnAppended(HistoryLoadSession local, int first, int added, TaskCompletionSource firstPage, GoToTarget target)
    {
        if (!ReferenceEquals(session, local))
        {
            return;
        }

        Rows.NotifyAppended(first, added);
        GraphLaneCount = Math.Max(1, local.Layout.LaneCount);
        UpdateAuthors(local.Store);
        UpdateStatusText(local);

        if (!firstPage.Task.IsCompleted)
        {
            IsLoading = false;
            _ = ApplyGoToAsync(local, target);
            firstPage.TrySetResult();
            _ = WriteCommitGraphAsync();
        }
    }

    private async Task WriteCommitGraphAsync()
    {
        if (commitGraph is null || workspace.Repo is not { } repo || !settings.Get<HistorySettings>().WriteCommitGraph)
        {
            return;
        }

        try
        {
            await commitGraph.EnsureAsync(repo, lifetime.Token);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
            return;
        }
    }

    private async Task ApplyInfoAsync(Task<HistoryRepoInfo> infoTask, HistoryLoadSession local)
    {
        HistoryRepoInfo info = await infoTask;

        if (ReferenceEquals(session, local))
        {
            ApplyInfo(info);
        }
    }

    private void ApplyInfo(HistoryRepoInfo info)
    {
        repoInfo = info;
        Details.RepoInfo = info;
        CurrentBranchLabel = info.Refs.HeadBranch ?? "HEAD";

        if (rowContext is not null)
        {
            rowContext.Refs = info.Refs;
            Rows.RefreshRows();
        }
    }

    private void FinishLoad(HistoryLoadSession local)
    {
        if (!ReferenceEquals(session, local))
        {
            return;
        }

        IsEmpty = local.Store.Count == 0;
        UpdateStatusText(local);
    }

    private void UpdateStatusText(HistoryLoadSession local)
    {
        int count = local.Store.Count;
        string suffix = local.IsComplete ? string.Empty : " so far";
        StatusText = count == 0 && local.IsComplete ? "No commits" : $"{count:N0} commits{suffix}";
    }

    private void UpdateAuthors(HistoryCommitStore store)
    {
        for (; authorKeysSeen < store.DistinctAuthorCount; authorKeysSeen++)
        {
            string name = store.NameOfKey(authorKeysSeen);

            if (!Authors.Contains(name))
            {
                InsertSorted(name);
            }
        }
    }

    private void InsertSorted(string name)
    {
        int index = 1;

        while (index < Authors.Count && string.Compare(Authors[index], name, StringComparison.CurrentCultureIgnoreCase) < 0)
        {
            index++;
        }

        Authors.Insert(index, name);
    }

    private void ResetRows()
    {
        session?.Dispose();
        session = null;
        rowContext = null;
        Rows.Reset(null);
        Rows.SetUncommitted(0);
        IsLoading = false;
        IsEmpty = false;
        StatusText = string.Empty;
    }

    private async Task RefreshUncommittedAsync(RepoContext repo, CancellationToken token)
    {
        if (IsFiltered)
        {
            Rows.SetUncommitted(0);
            return;
        }

        try
        {
            StatusWorkingTree changes = await status.GetStatusAsync(repo, token);
            Rows.SetUncommitted(IsFiltered ? 0 : changes.Entries.Length);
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

    private void Subscribe()
    {
        if (isSubscribed)
        {
            return;
        }

        isSubscribed = true;
        workspace.RepositoryChanged += OnRepositoryChanged;
        bisect.Changed += OnBisectChanged;
    }

    private void Unsubscribe()
    {
        if (!isSubscribed)
        {
            return;
        }

        isSubscribed = false;
        workspace.RepositoryChanged -= OnRepositoryChanged;
        bisect.Changed -= OnBisectChanged;
    }

    private void OnRepositoryChanged(object? sender, RepoChangedEventArgs e)
    {
        _ = RefreshAfterChangeAsync(e.Flags);
    }

    private async Task RefreshAfterChangeAsync(RepoChangeFlags flags)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        try
        {
            if ((flags & RefChanges) != 0 && await RefreshRefsAsync(repo))
            {
                return;
            }

            if ((flags & StatusChanges) != 0)
            {
                await RefreshUncommittedAsync(repo, lifetime.Token);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
            return;
        }
        catch (GitError ex)
        {
            toasts.Warning($"Could not refresh the history: {ex.Message}");
        }
    }

    /// <summary>Re-reads the refs; true when the commits had to be loaded again, which also refreshes everything else.</summary>
    private async Task<bool> RefreshRefsAsync(RepoContext repo)
    {
        HistoryRepoInfo info = await infoLoader.LoadAsync(repo, lifetime.Token);
        bool reload = NeedsReload(info.Refs);
        ApplyInfo(info);

        if (!reload)
        {
            return false;
        }

        KeepSelectionAcrossReload();
        await ReloadAsync();
        return true;
    }

    private bool NeedsReload(HistoryRefIndex newRefs)
    {
        if (session is null)
        {
            return true;
        }

        HistoryRefIndex old = repoInfo.Refs;

        if (EffectiveScope == HistoryScopeKind.CurrentBranch)
        {
            return newRefs.HeadId != old.HeadId;
        }

        return newRefs.Tips.Any(tip => !old.IsTip(tip) && !session.Store.Contains(tip)) || old.Tips.Any(tip => !newRefs.IsTip(tip) && IsLeafInStore(tip));
    }

    private bool IsLeafInStore(GitObjectId tip)
    {
        if (session is null || !session.Store.TryGetIndex(tip, out int index))
        {
            return false;
        }

        foreach (int _ in session.Store.ChildrenOf(index))
        {
            return false;
        }

        return true;
    }

    private void OnBisectChanged(object? sender, EventArgs e)
    {
        dispatcher.Post(HandleBisectChanged);
    }

    private void HandleBisectChanged()
    {
        Rows.RefreshRows();
        OnPropertyChanged(nameof(IsBisectActive));
        OnScopeStateChanged();

        if (bisect.IsActive == bisectWasActive)
        {
            return;
        }

        bisectWasActive = bisect.IsActive;
        KeepSelectionAcrossReload();
        _ = ReloadAsync();
    }
}
