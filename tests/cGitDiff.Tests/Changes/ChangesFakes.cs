using cGitDiff.Core.Commit;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Lfs;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Staging;
using cGitDiff.Core.Stash;
using cGitDiff.Core.Status;
using cGitDiff.Core.Sync;
using cGitDiff.Core.Undo;
using cGitDiff.Menus;
using cGitDiff.Platform;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Changes;

/// <summary>Builds the status entries tests need without spelling out all seven fields.</summary>
public static class ChangesEntries
{
    public static StatusEntry Unstaged(string path)
    {
        return new StatusEntry(path, null, StatusCode.Unmodified, StatusCode.Modified, StatusConflictKind.None, false, false);
    }

    public static StatusEntry Staged(string path)
    {
        return new StatusEntry(path, null, StatusCode.Modified, StatusCode.Unmodified, StatusConflictKind.None, false, false);
    }

    public static StatusEntry Both(string path)
    {
        return new StatusEntry(path, null, StatusCode.Modified, StatusCode.Modified, StatusConflictKind.None, false, false);
    }

    public static StatusEntry Untracked(string path)
    {
        return new StatusEntry(path, null, StatusCode.Untracked, StatusCode.Untracked, StatusConflictKind.None, false, true);
    }

    public static StatusEntry Conflicted(string path)
    {
        return new StatusEntry(path, null, StatusCode.Unmerged, StatusCode.Unmerged, StatusConflictKind.BothModified, false, false);
    }

    public static StatusEntry Renamed(string path, string originalPath)
    {
        return new StatusEntry(path, originalPath, StatusCode.Renamed, StatusCode.Unmodified, StatusConflictKind.None, false, false);
    }

    public static StatusWorkingTree Status(string? branch, params StatusEntry[] entries)
    {
        return new StatusWorkingTree(new StatusBranchHeader(branch, GitObjectId.Empty, null, 0, 0), entries);
    }
}

public sealed class FakeStatusService : IStatusService
{
    private int calls;

    public StatusWorkingTree Status { get; set; } = ChangesEntries.Status("main");

    public int Calls => calls;

    /// <summary>When set, a status call waits for it, which lets a test hold a refresh in flight.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public Exception? Failure { get; set; }

    /// <summary>Completes when the first status call has started, so a test can act while it is in flight.</summary>
    public TaskCompletionSource Called { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return GetStatusAsync(repo, StatusUntrackedMode.Normal, cancellationToken);
    }

    public async Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, StatusUntrackedMode untracked, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref calls);
        Called.TrySetResult();

        if (Failure is not null)
        {
            throw Failure;
        }

        TaskCompletionSource? gate = Gate;

        if (gate is not null)
        {
            await gate.Task;
        }

        return Status;
    }
}

public sealed class FakeLfsMarkProvider : ILfsMarkProvider
{
    public Dictionary<string, LfsMark> Marks { get; } = [];

    public int Calls { get; private set; }

    /// <summary>When set, a marks call waits for it, which lets a test hold the badges back.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public Exception? Failure { get; set; }

    public async Task<IReadOnlyDictionary<string, LfsMark>> GetMarksAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        Calls++;

        if (Failure is not null)
        {
            throw Failure;
        }

        if (Gate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        return Marks;
    }
}

public sealed class FakeStagingService : IStagingService
{
    public List<string> Calls { get; } = [];

    public List<IReadOnlyList<string>> Paths { get; } = [];

    public List<(string Patch, StagingPatchApplyTarget Target, bool Reverse)> Patches { get; } = [];

    public IReadOnlyList<string> Preview { get; set; } = [];

    public Exception? PreviewFailure { get; set; }

    public Task StageAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        return Record("stage", paths);
    }

    public Task UnstageAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        return Record("unstage", paths);
    }

    public Task StageAllAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Record("stage-all", []);
    }

    public Task UnstageAllAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Record("unstage-all", []);
    }

    public Task DiscardAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        return Record("discard", paths);
    }

    public Task DiscardAllUnstagedAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Record("discard-all", []);
    }

    public Task ApplyPatchAsync(RepoContext repo, string patch, StagingPatchApplyTarget target, bool reverse, CancellationToken cancellationToken)
    {
        Patches.Add((patch, target, reverse));
        return Record("apply", []);
    }

    public Task<IReadOnlyList<string>> PreviewCleanAsync(RepoContext repo, StagingCleanOptions options, CancellationToken cancellationToken)
    {
        Calls.Add("preview-clean");
        return PreviewFailure is null ? Task.FromResult(Preview) : Task.FromException<IReadOnlyList<string>>(PreviewFailure);
    }

    public Task CleanAsync(RepoContext repo, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        return Record("clean", paths);
    }

    public Task CleanAsync(RepoContext repo, IReadOnlyList<string> paths, StagingCleanOptions options, CancellationToken cancellationToken)
    {
        return Record("clean", paths);
    }

    public Task AddIgnorePatternAsync(RepoContext repo, string pattern, CancellationToken cancellationToken)
    {
        return Record("ignore:" + pattern, []);
    }

    public Task AddIgnorePatternAsync(RepoContext repo, string pattern, StagingIgnoreTarget target, CancellationToken cancellationToken)
    {
        return Record($"ignore:{target}:{pattern}", []);
    }

    private Task Record(string call, IReadOnlyList<string> paths)
    {
        Calls.Add(call);
        Paths.Add(paths);
        return Task.CompletedTask;
    }
}

public sealed class FakeStashService : IStashService
{
    public List<StashPushRequest> Pushes { get; } = [];

    public bool PushResult { get; set; } = true;

    /// <summary>The stash list, newest first; a push that did something puts its stash on top.</summary>
    public List<StashEntry> Entries { get; } = [];

    public List<cGitDiff.Core.Git.GitObjectId> Popped { get; } = [];

    public Task<bool> PushAsync(RepoContext repo, StashPushRequest request, CancellationToken cancellationToken)
    {
        Pushes.Add(request);

        if (PushResult)
        {
            Entries.Insert(0, new StashEntry(0, cGitDiff.Core.Git.GitObjectId.Parse(new string((char)('a' + Pushes.Count), 40)), "WIP on main", "main", DateTimeOffset.UnixEpoch));
        }

        return Task.FromResult(PushResult);
    }

    public Task<IReadOnlyList<StashEntry>> ListAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<StashEntry>>([.. Entries]);
    }

    public Task<MergeOperationOutcome> ApplyAsync(RepoContext repo, cGitDiff.Core.Git.GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken)
    {
        return Task.FromResult(MergeOperationOutcome.Completed);
    }

    public Task<MergeOperationOutcome> PopAsync(RepoContext repo, cGitDiff.Core.Git.GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken)
    {
        Popped.Add(stash);
        Entries.RemoveAll(entry => entry.Id == stash);
        return Task.FromResult(MergeOperationOutcome.Completed);
    }

    public Task DropAsync(RepoContext repo, int index, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task BranchAsync(RepoContext repo, int index, string branchName, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DiffFileChange>> GetFilesAsync(RepoContext repo, int index, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<DiffFileChange>>([]);
    }
}

public sealed class FakeCommitService : ICommitService
{
    public List<CommitRequest> Requests { get; } = [];

    public string? LastMessage { get; set; }

    public string? PendingMessage { get; set; }

    public Exception? Failure { get; set; }

    public Task<CommitResult> CommitAsync(RepoContext repo, CommitRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);

        if (Failure is not null)
        {
            throw Failure;
        }

        return Task.FromResult(new CommitResult(GitObjectId.Parse(new string('a', GitObjectId.Sha1HexLength)), request.Message.Split('\n')[0]));
    }

    public Exception? LastMessageFailure { get; set; }

    public Task<string?> GetLastCommitMessageAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return LastMessageFailure is null ? Task.FromResult(LastMessage) : Task.FromException<string?>(LastMessageFailure);
    }

    public Task<string?> GetPendingMessageAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Task.FromResult(PendingMessage);
    }
}

public sealed class FakeSyncService : ISyncService
{
    public List<SyncPushRequest> Pushes { get; } = [];

    public Exception? PushFailure { get; set; }

    public Task FetchAsync(RepoContext repo, SyncFetchRequest request, IProgress<cGitDiff.Core.Git.GitProgress>? progress, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task<MergeOperationOutcome> PullAsync(RepoContext repo, SyncPullRequest request, IProgress<cGitDiff.Core.Git.GitProgress>? progress, CancellationToken cancellationToken)
    {
        return Task.FromResult(MergeOperationOutcome.Completed);
    }

    public Task PushAsync(RepoContext repo, SyncPushRequest request, IProgress<cGitDiff.Core.Git.GitProgress>? progress, CancellationToken cancellationToken)
    {
        Pushes.Add(request);
        return PushFailure is null ? Task.CompletedTask : Task.FromException(PushFailure);
    }
}

public sealed class FakeRefService : IRepoRefService
{
    public RepoRefs Refs { get; set; } = new([], [], [], new RepoHeadInfo("main", GitObjectId.Empty), "main");

    public Task<RepoRefs> GetRefsAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Task.FromResult(Refs);
    }
}

public sealed class FakeDiffService : IDiffService
{
    public List<(DiffTarget Target, string Path)> Requests { get; } = [];

    public Task<IReadOnlyList<DiffFileChange>> GetChangesAsync(RepoContext repo, DiffTarget target, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<DiffFileChange>>([]);
    }

    public Task<DiffFile> GetFileDiffAsync(RepoContext repo, DiffTarget target, string path, DiffOptions options, CancellationToken cancellationToken)
    {
        Requests.Add((target, path));
        return Task.FromResult(new DiffFile(path, null, DiffFileChangeStatus.Modified, null, null, false, false, false, false, null, null, string.Empty, []));
    }

    public Task<byte[]> GetBlobAsync(RepoContext repo, string rev, string path, CancellationToken cancellationToken)
    {
        return Task.FromResult(Array.Empty<byte>());
    }
}

public sealed class FakeShellNavigator : IWorkspaceNavigator
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged
    {
        add
        {
        }

        remove
        {
        }
    }

    public List<(WorkspacePageKey Key, object? Parameter)> Navigations { get; } = [];

    public WorkspacePageKey? CurrentKey => null;

    public IWorkspacePageViewModel? CurrentPage => null;

    public bool CanGoBack => false;

    public bool CanGoForward => false;

    public Task NavigateAsync(WorkspacePageKey key, object? parameter)
    {
        Navigations.Add((key, parameter));
        return Task.CompletedTask;
    }

    public Task GoBackAsync()
    {
        return Task.CompletedTask;
    }

    public Task GoForwardAsync()
    {
        return Task.CompletedTask;
    }

    public Task RestoreAsync()
    {
        return Task.CompletedTask;
    }
}

public sealed class FakeExternalLauncher : IPlatformExternalLauncher
{
    public List<string> Opened { get; } = [];

    public Exception? Failure { get; set; }

    public void ShowInExplorer(string path)
    {
        Opened.Add("explorer:" + path);
        ThrowConfiguredFailure();
    }

    public void OpenFolder(string folder)
    {
        Opened.Add("folder:" + folder);
    }

    public void OpenTerminal(string folder)
    {
        Opened.Add("terminal:" + folder);
    }

    public void OpenFile(string path)
    {
        Opened.Add("file:" + path);
        ThrowConfiguredFailure();
    }

    private void ThrowConfiguredFailure()
    {
        if (Failure is not null)
        {
            throw Failure;
        }
    }

    public bool TryOpenUri(Uri uri)
    {
        return true;
    }
}

public sealed class FakeFileMenuContributor : IMenuFileContributor
{
    public List<MenuFileContext> Contexts { get; } = [];

    public IReadOnlyList<MenuItemModel> GetItems(MenuFileContext context)
    {
        Contexts.Add(context);
        return [new MenuItemModel { Header = "Contributed", Group = "contrib", Order = 100 }];
    }
}


/// <summary>Answers every undo question with the plan the test gives it, and counts the undos it was asked to run.</summary>
public sealed class FakeUndoService : IUndoService
{
    public UndoPlan? Plan { get; set; }

    public int Undone { get; private set; }

    public Task<UndoPlan?> GetPlanAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Task.FromResult(Plan);
    }

    public Task UndoAsync(RepoContext repo, UndoPlan plan, CancellationToken cancellationToken)
    {
        Undone++;
        return Task.CompletedTask;
    }
}
