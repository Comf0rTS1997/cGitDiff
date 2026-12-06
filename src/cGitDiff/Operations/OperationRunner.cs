using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using cGitDiff.Core.Git;
using cGitDiff.Core.Stash;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Platform;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Operations;

/// <summary>One per shell window; shows what runs, reports how it ended and asks the workspace to refresh.</summary>
public sealed partial class OperationRunner : ObservableObject, IOperationRunner
{
    private const string CancelledFormat = "{0} was cancelled.";
    private const string SilentFailureFormat = "{0} failed: {1}";
    private const string FailedTitleFormat = "{0} failed";
    private const string AutostashTitle = "Local changes are in the way";
    private const string AutostashPromptFormat = "{0}{1}{1}Stash your changes, run \"{2}\" again, then restore them?";
    private const string AutostashConfirmText = "Stash, run, restore";
    private const string AutostashKeptText = "Your changes are kept in the stash list until the operation is done.";
    private const string CancelText = "Cancel";

    private readonly IWorkspace workspace;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;
    private readonly IOperationAutostash autostash;
    private readonly IPlatformUiDispatcher dispatcher;
    private readonly List<OperationState> running = [];

    [ObservableProperty]
    private OperationState? current;

    public OperationRunner(IWorkspace workspace, IDialogService dialogs, IToastService toasts, IOperationAutostash autostash, IPlatformUiDispatcher dispatcher)
    {
        this.workspace = workspace;
        this.dialogs = dialogs;
        this.toasts = toasts;
        this.autostash = autostash;
        this.dispatcher = dispatcher;
    }

    public async Task<OperationRunResult<T>> RunAsync<T>(OperationRequest<T> request)
    {
        // The repository is fixed now, so a worktree switch while the operation runs cannot redirect its autostash.
        var repo = request.Repo ?? workspace.Repo;
        var refreshed = false;
        try
        {
            var result = await ExecuteAsync(request, repo);

            // The refresh goes first so a toast or a modal error dialog never holds it back.
            workspace.RequestRefresh(request.Refresh);
            refreshed = true;
            await ReportAsync(request, result);
            return result;
        }
        finally
        {
            if (!refreshed)
            {
                workspace.RequestRefresh(request.Refresh);
            }
        }
    }

    // The operation stops showing in the status bar when it ends, before any dialog about it waits for the user.
    private async Task<OperationRunResult<T>> ExecuteAsync<T>(OperationRequest<T> request, RepoContext? repo)
    {
        using var source = new CancellationTokenSource();
        var state = Begin(request.Label, source);
        try
        {
            request.Started?.Invoke(state);
            var progress = new OperationProgress(state, dispatcher);
            var result = await AttemptAsync(() => request.Run(progress, source.Token), source.Token);
            if (CanRetryWithAutostash(request, repo, result))
            {
                result = await RetryWithAutostashAsync(request, repo!, progress, (GitError)result.Error!, source.Token);
            }

            return result;
        }
        finally
        {
            End(state);
        }
    }

    private static async Task<OperationRunResult<T>> AttemptAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        try
        {
            return OperationRunResult<T>.Success(await work());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return OperationRunResult<T>.Cancelled();
        }
        catch (Exception exception) when (exception is GitError or IOException or UnauthorizedAccessException)
        {
            return OperationRunResult<T>.Failure(exception);
        }
    }

    private bool CanRetryWithAutostash<T>(OperationRequest<T> request, RepoContext? repo, OperationRunResult<T> result)
    {
        return request.OfferAutostash
            && autostash.IsAvailable
            && repo is not null
            && result.Error is GitError error
            && OperationAutostashTrigger.IsLocalChangesRefusal(error);
    }

    private async Task<OperationRunResult<T>> RetryWithAutostashAsync<T>(
        OperationRequest<T> request,
        RepoContext repo,
        IProgress<GitProgress> progress,
        GitError refusal,
        CancellationToken cancellationToken)
    {
        var message = string.Format(AutostashPromptFormat, refusal.Message, Environment.NewLine, request.Label);
        var confirmed = await dialogs.ConfirmAsync(new ConfirmDialogRequest(AutostashTitle, message, AutostashConfirmText, CancelText));
        if (!confirmed)
        {
            return OperationRunResult<T>.Cancelled();
        }

        var value = default(T);
        var outcome = StashAutostashOutcome.NothingToStash;
        var retried = await AttemptAsync(
            async () =>
            {
                outcome = await autostash.RunAroundAsync(repo, async () => value = await request.Run(progress, cancellationToken), cancellationToken);
                return true;
            },
            cancellationToken);

        if (retried.IsSuccess && outcome == StashAutostashOutcome.KeptForUnfinishedOperation)
        {
            toasts.Info(AutostashKeptText);
        }

        return retried.IsSuccess ? OperationRunResult<T>.Success(value!) : new OperationRunResult<T>(retried.Status, default, retried.Error);
    }

    private async Task ReportAsync<T>(OperationRequest<T> request, OperationRunResult<T> result)
    {
        switch (result.Status)
        {
            case OperationStatus.Cancelled when !request.Silent:
                toasts.Info(request.CancelMessage?.Invoke() is { Length: > 0 } detail ? detail : string.Format(CancelledFormat, request.Label));
                break;
            case OperationStatus.Failed when request.Silent:
                // The command stays in the git log with its failure; the caller decides whether to tell the user.
                Trace.TraceWarning(string.Format(SilentFailureFormat, request.Label, result.Error!.Message));
                break;
            case OperationStatus.Failed:
                var title = string.Format(FailedTitleFormat, request.Label);
                await dialogs.ShowErrorAsync(ErrorDialogRequest.FromException(title, result.Error!));
                break;
        }
    }

    private OperationState Begin(string label, CancellationTokenSource source)
    {
        var state = new OperationState(label, source.Cancel);
        running.Add(state);
        Current = state;
        return state;
    }

    private void End(OperationState state)
    {
        running.Remove(state);
        Current = running.Count > 0 ? running[^1] : null;
    }
}
