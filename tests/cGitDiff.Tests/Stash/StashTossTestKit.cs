using cGitDiff.Changes;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Changes;
using Wpf.Ui.Controls;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Stash;

/// <summary>The real stash actions and Changes operations of a window over fakes of git, with a recorder on the toss of that window.</summary>
public sealed class StashTossTestKit : IDisposable
{
    public StashTossTestKit()
        : this(null)
    {
    }

    public StashTossTestKit(IStashService? stashes)
        : this(stashes, new StashToss())
    {
    }

    /// <summary>As above, over a toss the test made, for instance one that reports its faults to a recorder.</summary>
    public StashTossTestKit(IStashService? stashes, StashToss toss)
    {
        Toss = toss;
        Toss.Started += (_, flight) => Flights.Add(flight);
        Actions = new StashActions(Host.Workspace, stashes ?? Host.Stash, Host.Runner, Host.Dialogs, Host.Safety, Host.Toasts, new PickerRefCache(Host.Refs, Host.Workspace), new ServiceCollection().BuildServiceProvider(), Toss);
        Operations = new ChangesOperations(Host.Workspace, Host.Staging, Actions, Host.Status, Host.Runner, Host.Safety, Host.Dialogs, Host.Toasts);
    }

    /// <summary>As above, with the dialogs of the window in the test's hands, so an error dialog can stay open.</summary>
    public StashTossTestKit(IStashService stashes, IDialogService dialogs)
    {
        Toss = new StashToss();
        Toss.Started += (_, flight) => Flights.Add(flight);
        var runner = new OperationRunner(Host.Workspace, dialogs, Host.Toasts, new FakeAutostash(), new FakeUiDispatcher());
        Actions = new StashActions(Host.Workspace, stashes, runner, dialogs, Host.Safety, Host.Toasts, new PickerRefCache(Host.Refs, Host.Workspace), new ServiceCollection().BuildServiceProvider(), Toss);
        Operations = new ChangesOperations(Host.Workspace, Host.Staging, Actions, Host.Status, runner, Host.Safety, dialogs, Host.Toasts);
    }

    public ChangesTestHost Host { get; } = new();

    public StashToss Toss { get; }

    public StashActions Actions { get; }

    public ChangesOperations Operations { get; }

    public List<StashTossFlight> Flights { get; } = [];

    public void Dispose()
    {
        Host.Dispose();
    }
}

/// <summary>Dialogs whose error dialog stays open until the test closes it, as a modal dialog does.</summary>
public sealed class StashTossGatedDialogs : IDialogService
{
    private readonly TaskCompletionSource shown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when the error dialog opens.</summary>
    public Task ErrorShown => shown.Task;

    public void CloseError()
    {
        closed.SetResult();
    }

    public void AttachHost(ContentDialogHost host)
    {
    }

    public Task<bool> ConfirmAsync(ConfirmDialogRequest request)
    {
        return Task.FromResult(true);
    }

    public Task<bool> ConfirmDangerAsync(DangerDialogRequest request)
    {
        return Task.FromResult(true);
    }

    public Task ShowErrorAsync(ErrorDialogRequest request)
    {
        shown.SetResult();
        return closed.Task;
    }

    public Task<string?> PromptTextAsync(PromptDialogRequest request)
    {
        return Task.FromResult<string?>(request.InitialText);
    }

    public Task<int?> ChooseAsync(ChoiceDialogRequest request)
    {
        return Task.FromResult<int?>(request.InitialIndex);
    }

    public Task<bool> ShowCustomAsync(CustomDialogRequest request)
    {
        return Task.FromResult(true);
    }
}

/// <summary>A stash service whose push waits for the test, so a stash can be held in flight, and can end in an error.</summary>
public sealed class StashTossGatedStashService : IStashService
{
    private readonly List<(StashPushRequest Request, TaskCompletionSource<bool> Gate)> pushes = [];
    private readonly SemaphoreSlim started = new(0);
    private readonly Lock gate = new();

    public Task<bool> PushAsync(RepoContext repo, StashPushRequest request, CancellationToken cancellationToken)
    {
        var source = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        cancellationToken.Register(() => source.TrySetCanceled(cancellationToken));

        lock (gate)
        {
            pushes.Add((request, source));
        }

        started.Release();
        return source.Task;
    }

    /// <summary>Completes when the given number of pushes have reached git, since the operation runner may start them on another thread.</summary>
    public async Task WaitForPushesAsync(int count)
    {
        for (int index = 0; index < count; index++)
        {
            await started.WaitAsync();
        }
    }

    /// <summary>Lets the push of the first request that matches end, with a stash made or with nothing to stash.</summary>
    public void Finish(Func<StashPushRequest, bool> which, bool stashed)
    {
        Of(which).SetResult(stashed);
    }

    public void Break(Func<StashPushRequest, bool> which)
    {
        Of(which).SetException(new GitError(["stash", "push"], 1, "fatal: the stash failed"));
    }

    private TaskCompletionSource<bool> Of(Func<StashPushRequest, bool> which)
    {
        lock (gate)
        {
            return pushes.First(push => which(push.Request)).Gate;
        }
    }

    public Task<IReadOnlyList<StashEntry>> ListAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<StashEntry>>([]);
    }

    public Task<MergeOperationOutcome> ApplyAsync(RepoContext repo, GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public Task<MergeOperationOutcome> PopAsync(RepoContext repo, GitObjectId stash, StashRestoreMode mode, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public Task DropAsync(RepoContext repo, int index, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public Task BranchAsync(RepoContext repo, int index, string branchName, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }

    public Task<IReadOnlyList<DiffFileChange>> GetFilesAsync(RepoContext repo, int index, CancellationToken cancellationToken)
    {
        throw new NotSupportedException();
    }
}

/// <summary>Keeps the faults a toss reported, so a test can see that one was surfaced.</summary>
public sealed class StashTossFaultRecorder : IStashTossFaultLog
{
    private readonly List<Exception> reported = [];

    public IReadOnlyList<Exception> Reported
    {
        get
        {
            lock (reported)
            {
                return [.. reported];
            }
        }
    }

    public void Report(Exception fault)
    {
        lock (reported)
        {
            reported.Add(fault);
        }
    }
}
