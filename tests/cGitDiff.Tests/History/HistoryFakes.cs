using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using cGitDiff.Core.Bisect;
using cGitDiff.Dialogs;
using cGitDiff.Core.Diff;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Core.Undo;
using cGitDiff.Menus;
using cGitDiff.Platform;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.History;

/// <summary>Serves a fixed commit list in batches, counting how many batches were pulled and which queries ran.</summary>
public sealed class HistoryFakeLogService : IHistoryLogService
{
    private readonly IReadOnlyList<HistoryCommitHeader> commits;

    public HistoryFakeLogService(IReadOnlyList<HistoryCommitHeader> commits)
    {
        this.commits = commits;
    }

    public List<HistoryLogQuery> Queries { get; } = [];

    public int BatchesPulled { get; private set; }

    public int Cancelled { get; private set; }

    public Dictionary<string, GitObjectId> Revisions { get; } = [];

    public HistoryCommitSignature Signature { get; set; } = HistoryCommitSignature.None;

    public List<GitObjectId> DetailRequests { get; } = [];

    public List<DiffFileChange> Files { get; } = [];

    public Exception? DetailsFailure { get; set; }

    public Exception? StreamFailure { get; set; }

    public async IAsyncEnumerable<HistoryCommitBatch> StreamAsync(RepoContext repo, HistoryLogQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Queries.Add(query);
        int position = 0;

        if (StreamFailure is not null)
        {
            await Task.Yield();
            throw StreamFailure;
        }

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
                HistoryCommitHeader[] page = commits.Skip(position).Take(HistoryCommitBatch.BatchSize).ToArray();
                position += page.Length;
                BatchesPulled++;
                yield return new HistoryCommitBatch(page, position >= commits.Count);

                if (position >= commits.Count)
                {
                    yield break;
                }
            }
        }
        finally
        {
            if (cancellationToken.IsCancellationRequested)
            {
                Cancelled++;
            }
        }
    }

    public Task<HistoryCommitDetails> GetDetailsAsync(RepoContext repo, GitObjectId id, CancellationToken cancellationToken)
    {
        DetailRequests.Add(id);

        if (DetailsFailure is not null)
        {
            return Task.FromException<HistoryCommitDetails>(DetailsFailure);
        }

        HistoryCommitHeader header = commits.First(commit => commit.Id == id);
        return Task.FromResult(new HistoryCommitDetails(header, header.Subject + "\n\nbody of " + header.Subject, Signature, ["main"], Files.ToList()));
    }

    public Task<HistoryCommitHeader?> GetHeaderAsync(RepoContext repo, string rev, CancellationToken cancellationToken)
    {
        return Task.FromResult(commits.FirstOrDefault(commit => commit.Id.ToString().StartsWith(rev, StringComparison.Ordinal)));
    }

    public Task<IReadOnlyList<HistoryReflogEntry>> GetReflogAsync(RepoContext repo, string refName, int skip, int maxCount, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<HistoryReflogEntry>>([]);
    }

    /// <summary>Runs at the start of every resolve, so a test can hold one back and let another overtake it.</summary>
    public Func<string, Task>? ResolveHook { get; set; }

    public async Task<GitObjectId?> ResolveAsync(RepoContext repo, string rev, CancellationToken cancellationToken)
    {
        if (ResolveHook is { } hook)
        {
            await hook(rev);
        }

        if (Revisions.TryGetValue(rev, out GitObjectId known))
        {
            return known;
        }

        HistoryCommitHeader? byPrefix = commits.FirstOrDefault(commit => commit.Id.ToString().StartsWith(rev, StringComparison.Ordinal));
        return byPrefix?.Id;
    }

    /// <summary>Answers IsAncestorAsync; every commit is an ancestor until a test says otherwise.</summary>
    public Func<GitObjectId, GitObjectId, bool> IsAncestor { get; set; } = (_, _) => true;

    public Task<bool> IsAncestorAsync(RepoContext repo, GitObjectId ancestor, GitObjectId descendant, CancellationToken cancellationToken)
    {
        return Task.FromResult(IsAncestor(ancestor, descendant));
    }
}

/// <summary>Answers the undo plan the test sets and counts how often the plan was asked for and run.</summary>
public sealed class HistoryFakeUndoService : IUndoService
{
    public UndoPlan? Plan { get; set; } = new(UndoKind.Reset, "Moves the branch back.", [], false);

    public int Planned { get; private set; }

    public int Undone { get; private set; }

    public Task<UndoPlan?> GetPlanAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Planned++;
        return Task.FromResult(Plan);
    }

    public Task UndoAsync(RepoContext repo, UndoPlan plan, CancellationToken cancellationToken)
    {
        Undone++;
        return Task.CompletedTask;
    }
}

/// <summary>Records the dialogs shown and answers from settable results; custom dialog content can be filled in by a callback.</summary>
public sealed class HistoryFakeDialogs : IDialogService
{
    public List<ConfirmDialogRequest> Confirms { get; } = [];

    public List<DangerDialogRequest> Dangers { get; } = [];

    public List<ErrorDialogRequest> Errors { get; } = [];

    public List<CustomDialogRequest> Customs { get; } = [];

    public bool ConfirmResult { get; set; } = true;

    public bool DangerResult { get; set; } = true;

    public bool CustomResult { get; set; } = true;

    public Action<object>? FillCustom { get; set; }

    public string? PromptResult { get; set; }

    public int? ChoiceResult { get; set; }

    public void AttachHost(Wpf.Ui.Controls.ContentDialogHost host)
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
        return Task.FromResult(DangerResult);
    }

    public Task ShowErrorAsync(ErrorDialogRequest request)
    {
        Errors.Add(request);
        return Task.CompletedTask;
    }

    public Task<string?> PromptTextAsync(PromptDialogRequest request) => Task.FromResult(PromptResult);

    public Task<int?> ChooseAsync(ChoiceDialogRequest request) => Task.FromResult(ChoiceResult);

    public Task<bool> ShowCustomAsync(CustomDialogRequest request)
    {
        Customs.Add(request);
        FillCustom?.Invoke(request.Content);
        return Task.FromResult(CustomResult);
    }
}

public sealed class HistoryFakeCommitGraphWriter : IHistoryCommitGraphWriter
{
    public int Calls { get; private set; }

    public Task<bool> EnsureAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(true);
    }
}

public sealed class HistoryFakeRefService : IRepoRefService
{
    public RepoRefs Refs { get; set; } = new([], [], [], new RepoHeadInfo("main", GitObjectId.Empty), null);

    public int Reads { get; private set; }

    public Task<RepoRefs> GetRefsAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Reads++;
        return Task.FromResult(Refs);
    }
}

public sealed class HistoryFakeWorktreeReader : IRepoWorktreeReader
{
    public List<RepoWorktreeInfo> Worktrees { get; } = [];

    public Task<IReadOnlyList<RepoWorktreeInfo>> ListAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<RepoWorktreeInfo>>(Worktrees.ToList());
    }
}

public sealed class HistoryFakeRemoteLinks : IHistoryRemoteLinkService
{
    public HistoryRemoteLink? Link { get; set; }

    public Task<HistoryRemoteLink?> GetLinkAsync(RepoContext repo, string? preferredRemote, CancellationToken cancellationToken)
    {
        return Task.FromResult(Link);
    }
}

public sealed class HistoryFakeStatusService : IStatusService
{
    public int Changes { get; set; }

    public Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return GetStatusAsync(repo, StatusUntrackedMode.Normal, cancellationToken);
    }

    public Task<StatusWorkingTree> GetStatusAsync(RepoContext repo, StatusUntrackedMode untracked, CancellationToken cancellationToken)
    {
        StatusEntry[] entries = Enumerable.Range(0, Changes)
            .Select(index => new StatusEntry($"file{index}.txt", null, StatusCode.Unmodified, StatusCode.Modified, StatusConflictKind.None, false, false))
            .ToArray();

        return Task.FromResult(new StatusWorkingTree(new StatusBranchHeader("main", GitObjectId.Empty, null, 0, 0), entries));
    }
}

/// <summary>A navigator that only records where the page asked to go.</summary>
public sealed class HistoryFakeNavigator : IWorkspaceNavigator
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

    public WorkspacePageKey? CurrentKey => null;

    public IWorkspacePageViewModel? CurrentPage { get; set; }

    public bool CanGoBack => false;

    public bool CanGoForward => false;

    public List<(WorkspacePageKey Key, object? Parameter)> Navigations { get; } = [];

    public Task NavigateAsync(WorkspacePageKey key, object? parameter)
    {
        Navigations.Add((key, parameter));
        return Task.CompletedTask;
    }

    public Task GoBackAsync() => Task.CompletedTask;

    public Task GoForwardAsync() => Task.CompletedTask;

    public Task RestoreAsync() => Task.CompletedTask;
}

/// <summary>A bisect session the test switches on and off, with a fixed candidate range.</summary>
public sealed class HistoryFakeBisect : IBisectSession
{
    public event EventHandler? Changed;

    public bool IsActive { get; private set; }

    public GitObjectId TestCommit { get; set; }

    public HashSet<GitObjectId> Range { get; } = [];

    public Dictionary<GitObjectId, BisectMark> Marks { get; } = [];

    public bool IsInRange(GitObjectId id) => Range.Contains(id);

    public BisectMark MarkOf(GitObjectId id) => Marks.GetValueOrDefault(id, BisectMark.None);

    public void Activate(bool active)
    {
        IsActive = active;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

public sealed class HistoryFakeLauncher : IPlatformExternalLauncher
{
    public List<Uri> Opened { get; } = [];

    public void ShowInExplorer(string path)
    {
    }

    public void OpenFolder(string folder)
    {
    }

    public void OpenTerminal(string folder)
    {
    }

    public void OpenFile(string path)
    {
    }

    public bool TryOpenUri(Uri uri)
    {
        Opened.Add(uri);
        return true;
    }
}

/// <summary>Contributes whatever items the test puts in and remembers the contexts it was asked about.</summary>
public sealed class HistoryFakeCommitContributor : IMenuCommitContributor
{
    public List<cGitDiff.Menus.MenuItemModel> Items { get; } = [];

    public List<MenuCommitContext> Contexts { get; } = [];

    public IReadOnlyList<cGitDiff.Menus.MenuItemModel> GetItems(MenuCommitContext context)
    {
        Contexts.Add(context);
        return Items.ToList();
    }
}

public sealed class HistoryFakeRefContributor : IMenuRefContributor
{
    public List<cGitDiff.Menus.MenuItemModel> Items { get; } = [];

    public List<MenuRefContext> Contexts { get; } = [];

    public IReadOnlyList<cGitDiff.Menus.MenuItemModel> GetItems(MenuRefContext context)
    {
        Contexts.Add(context);
        return Items.ToList();
    }
}

/// <summary>Stands in for a Core service of a peer slice: records every call and answers with a finished task.</summary>
public class RecordingProxy : DispatchProxy
{
    public List<(string Method, object?[] Arguments)> Calls { get; } = [];

    public static T Create<T>(out RecordingProxy recorder)
        where T : class
    {
        T proxy = Create<T, RecordingProxy>();
        recorder = (RecordingProxy)(object)proxy;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        Calls.Add((targetMethod!.Name, args ?? []));
        Type returnType = targetMethod.ReturnType;

        if (returnType == typeof(Task))
        {
            return Task.CompletedTask;
        }

        if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
        {
            Type result = returnType.GetGenericArguments()[0];
            object? value = result.IsValueType ? Activator.CreateInstance(result) : null;
            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(result).Invoke(null, [value]);
        }

        return null;
    }
}
