using cGitDiff.Core.Branch;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Core.Status;
using cGitDiff.Core.Sync;
using cGitDiff.Core.Worktree;
using cGitDiff.Dialogs;
using cGitDiff.Platform;
using cGitDiff.Workspace;
using cGitDiff.Windowing;
using Wpf.Ui.Controls;

namespace cGitDiff.Tests.Pickers;

/// <summary>Hands back the refs a test set and counts the reads.</summary>
public sealed class FakeRefService : IRepoRefService
{
    public RepoRefs Refs { get; set; } = PickerData.Refs([], [], "main");

    public int Reads { get; private set; }

    public Task<RepoRefs> GetRefsAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Reads++;
        return Task.FromResult(Refs);
    }
}

public sealed class FakeBranchService : IBranchService
{
    public List<string> Calls { get; } = [];

    /// <summary>When set, a delete without force fails with this error.</summary>
    public GitError? SoftDeleteFailure { get; set; }

    /// <summary>Runs with the name of each created branch, so a test can make the next ref read list it.</summary>
    public Action<string>? AfterCreate { get; set; }

    public Task CreateAsync(RepoContext repo, string name, string startPoint, BranchTrackMode trackMode, bool checkout, CancellationToken cancellationToken)
    {
        Calls.Add($"create {name} {startPoint} {trackMode} checkout={checkout}");
        AfterCreate?.Invoke(name);
        return Task.CompletedTask;
    }

    public Task CheckoutAsync(RepoContext repo, string name, CancellationToken cancellationToken)
    {
        Calls.Add($"checkout {name}");
        return Task.CompletedTask;
    }

    public Task CheckoutDetachedAsync(RepoContext repo, string rev, CancellationToken cancellationToken)
    {
        Calls.Add($"detach {rev}");
        return Task.CompletedTask;
    }

    public Task CheckoutAndTrackAsync(RepoContext repo, string remoteBranch, string localName, CancellationToken cancellationToken)
    {
        Calls.Add($"track {remoteBranch} as {localName}");
        return Task.CompletedTask;
    }

    public Task RenameAsync(RepoContext repo, string oldName, string newName, CancellationToken cancellationToken)
    {
        Calls.Add($"rename {oldName} {newName}");
        return Task.CompletedTask;
    }

    public Task DeleteAsync(RepoContext repo, string name, bool force, CancellationToken cancellationToken)
    {
        Calls.Add($"delete {name} force={force}");
        return !force && SoftDeleteFailure is not null ? Task.FromException(SoftDeleteFailure) : Task.CompletedTask;
    }

    public Task DeleteRemoteAsync(RepoContext repo, string remote, string branch, CancellationToken cancellationToken)
    {
        Calls.Add($"deleteRemote {remote} {branch}");
        return Task.CompletedTask;
    }

    public Task SetUpstreamAsync(RepoContext repo, string branch, string upstream, CancellationToken cancellationToken)
    {
        Calls.Add($"upstream {branch} {upstream}");
        return Task.CompletedTask;
    }

    public Task UnsetUpstreamAsync(RepoContext repo, string branch, CancellationToken cancellationToken)
    {
        Calls.Add($"unsetUpstream {branch}");
        return Task.CompletedTask;
    }

    public Task<bool> IsMergedAsync(RepoContext repo, string branch, string into, CancellationToken cancellationToken)
    {
        return Task.FromResult(true);
    }
}

public sealed class FakeMergeService : IMergeService
{
    public List<string> Calls { get; } = [];

    public MergeOperationOutcome Outcome { get; set; } = MergeOperationOutcome.Completed;

    public Task<MergeOperationOutcome> MergeAsync(RepoContext repo, string rev, MergeMode mode, CancellationToken cancellationToken)
    {
        Calls.Add($"merge {rev} {mode}");
        return Task.FromResult(Outcome);
    }

    public Task<MergeOperationOutcome> RebaseAsync(RepoContext repo, string onto, CancellationToken cancellationToken)
    {
        Calls.Add($"rebase {onto}");
        return Task.FromResult(Outcome);
    }

    public Task<MergeOperationOutcome> CherryPickAsync(RepoContext repo, GitObjectId commit, CancellationToken cancellationToken)
    {
        return Task.FromResult(Outcome);
    }

    public Task<MergeOperationOutcome> RevertAsync(RepoContext repo, GitObjectId commit, CancellationToken cancellationToken)
    {
        return Task.FromResult(Outcome);
    }

    public Task ResetAsync(RepoContext repo, string target, MergeResetMode mode, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task<MergeOperationOutcome> ContinueAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken)
    {
        return Task.FromResult(Outcome);
    }

    public Task<MergeOperationOutcome> SkipAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken)
    {
        return Task.FromResult(Outcome);
    }

    public Task AbortAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

public sealed class FakeSyncService : ISyncService
{
    public List<SyncFetchRequest> Fetches { get; } = [];

    public List<SyncPushRequest> Pushes { get; } = [];

    /// <summary>When set, every fetch fails with this error.</summary>
    public GitError? FetchFailure { get; set; }

    /// <summary>The next pushes fail with these errors, in order.</summary>
    public Queue<GitError> PushFailures { get; } = new();

    public Task FetchAsync(RepoContext repo, SyncFetchRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken)
    {
        Fetches.Add(request);
        return FetchFailure is null ? Task.CompletedTask : Task.FromException(FetchFailure);
    }

    public Task<MergeOperationOutcome> PullAsync(RepoContext repo, SyncPullRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken)
    {
        return Task.FromResult(MergeOperationOutcome.Completed);
    }

    public Task PushAsync(RepoContext repo, SyncPushRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken)
    {
        Pushes.Add(request);
        return PushFailures.Count > 0 ? Task.FromException(PushFailures.Dequeue()) : Task.CompletedTask;
    }
}

public sealed class FakeStashService : IStashService
{
    public List<StashEntry> Entries { get; } = [];

    public List<string> Calls { get; } = [];

    public MergeOperationOutcome PopOutcome { get; set; } = MergeOperationOutcome.Completed;

    public List<DiffFileChange> Files { get; } = [];

    public int FileReads { get; private set; }

    public Task<IReadOnlyList<StashEntry>> ListAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<StashEntry>>(Entries.ToList());
    }

    public Task<bool> PushAsync(RepoContext repo, StashPushRequest request, CancellationToken cancellationToken)
    {
        Calls.Add($"push {request.Message} untracked={request.IncludeUntracked}");
        return Task.FromResult(true);
    }

    public async Task<MergeOperationOutcome> ApplyAsync(RepoContext repo, GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken)
    {
        int index = await StashById.RequireIndexAsync(this, repo, stash, cancellationToken);
        Calls.Add(mode == StashRestoreMode.WithIndex ? $"apply {index}" : $"apply {index} {mode}");
        return PopOutcome;
    }

    public async Task<MergeOperationOutcome> PopAsync(RepoContext repo, GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken)
    {
        int index = await StashById.RequireIndexAsync(this, repo, stash, cancellationToken);
        Calls.Add(mode == StashRestoreMode.WithIndex ? $"pop {index}" : $"pop {index} {mode}");
        return PopOutcome;
    }

    public Task DropAsync(RepoContext repo, int index, CancellationToken cancellationToken)
    {
        Calls.Add($"drop {index}");
        return Task.CompletedTask;
    }

    public Task BranchAsync(RepoContext repo, int index, string branchName, CancellationToken cancellationToken)
    {
        Calls.Add($"branch {index} {branchName}");
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DiffFileChange>> GetFilesAsync(RepoContext repo, int index, CancellationToken cancellationToken)
    {
        FileReads++;
        return Task.FromResult<IReadOnlyList<DiffFileChange>>(Files.ToList());
    }
}

public sealed class FakeWorktreeService : IWorktreeService
{
    public List<string> Calls { get; } = [];

    public List<string> PruneList { get; } = [];

    /// <summary>Runs just before a remove is recorded, so a test can look at what the other windows were doing by then.</summary>
    public Action? BeforeRemove { get; set; }

    public Task AddAsync(RepoContext repo, WorktreeAddRequest request, CancellationToken cancellationToken)
    {
        Calls.Add($"add {request.Path} {request.BranchMode} {request.Branch} {request.StartPoint} lock={request.Lock}");
        return Task.CompletedTask;
    }

    public Task RemoveAsync(RepoContext repo, string path, bool force, CancellationToken cancellationToken)
    {
        BeforeRemove?.Invoke();
        Calls.Add($"remove {path} force={force} from={repo.WorktreeRoot}");
        return Task.CompletedTask;
    }

    public Task LockAsync(RepoContext repo, string path, string? reason, CancellationToken cancellationToken)
    {
        Calls.Add($"lock {path} {reason}");
        return Task.CompletedTask;
    }

    public Task UnlockAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        Calls.Add($"unlock {path}");
        return Task.CompletedTask;
    }

    public Task MoveAsync(RepoContext repo, string path, string newPath, CancellationToken cancellationToken)
    {
        Calls.Add($"move {path} {newPath}");
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> PruneAsync(RepoContext repo, bool dryRun, CancellationToken cancellationToken)
    {
        Calls.Add($"prune dryRun={dryRun}");
        return Task.FromResult<IReadOnlyList<string>>(PruneList.ToList());
    }

    public Task RepairAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Calls.Add("repair");
        return Task.CompletedTask;
    }
}

public sealed class FakeWorktreeReader : IRepoWorktreeReader
{
    public List<RepoWorktreeInfo> Worktrees { get; } = [];

    public Task<IReadOnlyList<RepoWorktreeInfo>> ListAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<RepoWorktreeInfo>>(Worktrees.ToList());
    }
}

/// <summary>Answers status calls by worktree folder; a folder without an entry has no changes.</summary>
public sealed class FakeStatusService : IStatusService, IStatusWorktreeCounter
{
    private readonly Dictionary<string, string[]> changedByRoot = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Reads { get; } = [];

    public void SetChanges(string root, params string[] paths)
    {
        changedByRoot[Normalize(root)] = paths;
    }

    public Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return GetStatusAsync(repo, StatusUntrackedMode.Normal, cancellationToken);
    }

    public Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, StatusUntrackedMode untracked, CancellationToken cancellationToken)
    {
        Reads.Add(repo.WorktreeRoot);
        var paths = changedByRoot.TryGetValue(Normalize(repo.WorktreeRoot), out var changed) ? changed : [];
        var entries = paths.Select(path => new StatusEntry(path, null, StatusCode.Unmodified, StatusCode.Modified, StatusConflictKind.None, false, false)).ToArray();
        return Task.FromResult(new StatusWorkingTree(new StatusBranchHeader(null, default, null, 0, 0), entries));
    }

    public Task<StatusCounts> CountAsync(string worktreePath, CancellationToken cancellationToken)
    {
        Reads.Add(worktreePath);
        var paths = changedByRoot.TryGetValue(Normalize(worktreePath), out var changed) ? changed : [];
        return Task.FromResult(new StatusCounts(0, paths.Length, 0));
    }

    private static string Normalize(string root)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    }
}

public sealed class FakeDiffService : IDiffService
{
    public List<string> Shown { get; } = [];

    public Task<IReadOnlyList<DiffFileChange>> GetChangesAsync(RepoContext repo, DiffTarget target, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<DiffFileChange>>([]);
    }

    public Task<DiffFile> GetFileDiffAsync(RepoContext repo, DiffTarget target, string path, DiffOptions options, CancellationToken cancellationToken)
    {
        Shown.Add($"{target} {path}");
        return Task.FromResult(new DiffFile(path, null, DiffFileChangeStatus.Modified, null, null, false, false, false, false, null, null, string.Empty, []));
    }

    public Task<byte[]> GetBlobAsync(RepoContext repo, string rev, string path, CancellationToken cancellationToken)
    {
        return Task.FromResult(Array.Empty<byte>());
    }
}

/// <summary>Answers commit header reads from a table of subjects; an unknown revision does not resolve.</summary>
public sealed class FakePickerHistoryLog : IHistoryLogService
{
    public Dictionary<string, string> Subjects { get; } = [];

    public List<string> Reads { get; } = [];

    public IAsyncEnumerable<HistoryCommitBatch> StreamAsync(RepoContext repo, HistoryLogQuery query, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public Task<HistoryCommitDetails> GetDetailsAsync(RepoContext repo, GitObjectId id, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public Task<HistoryCommitHeader?> GetHeaderAsync(RepoContext repo, string rev, CancellationToken cancellationToken)
    {
        Reads.Add(rev);
        HistoryCommitHeader? header = Subjects.TryGetValue(rev, out var subject)
            ? new HistoryCommitHeader(PickerData.Id(1), System.Collections.Immutable.ImmutableArray<GitObjectId>.Empty, "Ann", "ann@example.com", "Ann", "ann@example.com", 0, 0, subject)
            : null;
        return Task.FromResult(header);
    }

    public Task<IReadOnlyList<HistoryReflogEntry>> GetReflogAsync(RepoContext repo, string refName, int skip, int maxCount, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public Task<GitObjectId?> ResolveAsync(RepoContext repo, string rev, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public Task<bool> IsAncestorAsync(RepoContext repo, GitObjectId ancestor, GitObjectId descendant, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }
}

public sealed class FakeLauncher : IPlatformExternalLauncher
{
    public List<string> Calls { get; } = [];

    public void ShowInExplorer(string path) => Calls.Add($"explorer {path}");

    public void OpenFolder(string folder) => Calls.Add($"folder {folder}");

    public void OpenTerminal(string folder) => Calls.Add($"terminal {folder}");

    public void OpenFile(string path) => Calls.Add($"file {path}");

    public bool TryOpenUri(Uri uri) => true;
}

/// <summary>Records window requests; a worktree path asked for twice is only activated, as the real service does.</summary>
public sealed class FakePickerWindows : IWindowingService
{
    public List<string> Focused { get; } = [];

    public List<string> Opened { get; } = [];

    public Task<bool> OpenShellAsync(string path)
    {
        Opened.Add(path);
        return Task.FromResult(true);
    }

    public Task<bool> FocusWorktreeAsync(IWorkspace requester, string path)
    {
        Focused.Add(path);
        return Task.FromResult(true);
    }

    public void ShowShellOrActivate()
    {
    }

    public void ShowSettings()
    {
    }

    public void ShowAbout()
    {
    }

    public bool TryActivate(string key) => false;

    public TWindow OpenOrActivate<TWindow>(string key)
        where TWindow : System.Windows.Window
    {
        throw new NotSupportedException();
    }

    public TWindow OpenOrActivate<TWindow>(string key, Action<TWindow, IServiceProvider> initialize)
        where TWindow : System.Windows.Window
    {
        throw new NotSupportedException();
    }
}

public sealed class FakeNavigator : IWorkspaceNavigator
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

    public Task GoBackAsync() => Task.CompletedTask;

    public Task GoForwardAsync() => Task.CompletedTask;

    public Task RestoreAsync() => Task.CompletedTask;
}

/// <summary>A dialog service that answers from what a test queued and lets it fill in custom dialog content before confirming.</summary>
public sealed class PickerDialogs : IDialogService
{
    public List<ConfirmDialogRequest> Confirms { get; } = [];

    public List<DangerDialogRequest> Dangers { get; } = [];

    public List<ErrorDialogRequest> Errors { get; } = [];

    public List<CustomDialogRequest> Customs { get; } = [];

    public List<ChoiceDialogRequest> Choices { get; } = [];

    /// <summary>Answers for the next choice dialogs, in order (null cancels); the initial pick answers once this runs dry.</summary>
    public Queue<int?> ChoiceAnswers { get; } = new();

    public bool ConfirmResult { get; set; } = true;

    public bool DangerResult { get; set; } = true;

    /// <summary>Answers for the next danger dialogs, in order; DangerResult answers once this runs dry.</summary>
    public Queue<bool> DangerAnswers { get; } = new();

    public bool CustomResult { get; set; } = true;

    /// <summary>Runs with the content of each custom dialog before it answers, so a test can type into it.</summary>
    public Action<object>? FillCustom { get; set; }

    /// <summary>The text a prompt returns; null cancels it.</summary>
    public string? PromptAnswer { get; set; }

    public Func<string, string?>? LastPromptValidate { get; private set; }

    public void AttachHost(ContentDialogHost host)
    {
    }

    public Task<bool> ConfirmAsync(ConfirmDialogRequest request)
    {
        Confirms.Add(request);
        return Task.FromResult(ConfirmResult);
    }

    public Task<bool> ConfirmDangerAsync(DangerDialogRequest request)
    {
        Dangers.Add(request);
        return Task.FromResult(DangerAnswers.Count > 0 ? DangerAnswers.Dequeue() : DangerResult);
    }

    public Task ShowErrorAsync(ErrorDialogRequest request)
    {
        Errors.Add(request);
        return Task.CompletedTask;
    }

    public Task<string?> PromptTextAsync(PromptDialogRequest request)
    {
        LastPromptValidate = request.Validate;
        return Task.FromResult(PromptAnswer);
    }

    public Task<int?> ChooseAsync(ChoiceDialogRequest request)
    {
        Choices.Add(request);
        return Task.FromResult(ChoiceAnswers.Count > 0 ? ChoiceAnswers.Dequeue() : request.InitialIndex);
    }

    public Task<bool> ShowCustomAsync(CustomDialogRequest request)
    {
        Customs.Add(request);
        FillCustom?.Invoke(request.Content);
        return Task.FromResult(CustomResult);
    }
}
