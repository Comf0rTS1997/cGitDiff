using System.Globalization;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.History;
using cGitDiff.Operations;
using cGitDiff.Toasts;

namespace cGitDiff.Bisect;

public sealed partial class BisectController
{
    private const string StartTitle = "Start bisect?";
    private const string StartConfirm = "Start bisect";
    private const string CannotStartTitle = "Cannot bisect";
    private const string CancelText = "Cancel";
    private const string StartLabel = "Start bisect";
    private const string PromptTitle = "Start bisect";
    private const string PromptLabel = "Last known good commit (id, branch or tag)";
    private const string PromptConfirm = "Continue";
    private const string PromptEmptyText = "Enter a commit id, branch or tag.";
    private const string UnknownRevisionFormat = "{0} is not a commit in this repository.";
    private const string HeadRevision = "HEAD";

    /// <summary>Asks about a bisect between two commits on one line of history, then starts it.</summary>
    public Task StartBetweenAsync(GitObjectId first, GitObjectId second)
    {
        return workspace.Repo is { } repo
            ? StartAsync(repo, token => service.PlanBetweenAsync(repo, first, second, token))
            : Task.CompletedTask;
    }

    /// <summary>Asks about a bisect from a good commit up to a bad descendant, then starts it.</summary>
    public Task StartFromAsync(GitObjectId good, GitObjectId bad)
    {
        return workspace.Repo is { } repo
            ? StartAsync(repo, token => service.PlanAsync(repo, good, bad, token))
            : Task.CompletedTask;
    }

    private async Task StartAsync(RepoContext repo, Func<CancellationToken, Task<BisectPlan>> plan)
    {
        BisectPlan? chosen = await TryPlanAsync(plan);

        if (chosen is null || !await ConfirmStartAsync(chosen))
        {
            return;
        }

        var request = new OperationRequest<BisectState>(StartLabel, (_, token) => service.StartAsync(repo, chosen.Good.Id, chosen.Bad.Id, token), RepoChangeFlags.All);
        OperationRunResult<BisectState> result = await RunAsync(request);

        if (result.IsSuccess)
        {
            await ShowThenApplyAsync(result.Value!);
            toasts.Info(BisectText.StartedToast);
        }
    }

    private async Task<BisectPlan?> TryPlanAsync(Func<CancellationToken, Task<BisectPlan>> plan)
    {
        try
        {
            return await plan(lifetime.Token);
        }
        catch (GitError error)
        {
            await dialogs.ShowErrorAsync(new ErrorDialogRequest(CannotStartTitle, error.Message, null));
            return null;
        }
    }

    private Task<bool> ConfirmStartAsync(BisectPlan plan)
    {
        return dialogs.ShowCustomAsync(new CustomDialogRequest(StartTitle, new BisectStartDialogViewModel(plan), StartConfirm, CancelText));
    }

    /// <summary>The palette entry: the commit selected in History is good and HEAD is bad, else the user names the good commit.</summary>
    private async Task StartFromSelectionAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        if (navigator.CurrentPage is HistoryViewModel history && history.SelectedTarget() is { IsHead: false } target && !target.Refs.HeadId.IsEmpty)
        {
            await StartFromAsync(target.Id, target.Refs.HeadId);
            return;
        }

        await StartFromTypedRevisionAsync(repo);
    }

    private async Task StartFromTypedRevisionAsync(RepoContext repo)
    {
        string? text = await dialogs.PromptTextAsync(new PromptDialogRequest(PromptTitle, PromptLabel, string.Empty, PromptConfirm, Validate));

        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        try
        {
            GitObjectId? good = await logs.ResolveAsync(repo, text.Trim(), lifetime.Token);
            GitObjectId? bad = await logs.ResolveAsync(repo, HeadRevision, lifetime.Token);

            if (good is null || bad is null)
            {
                await dialogs.ShowErrorAsync(new ErrorDialogRequest(CannotStartTitle, string.Format(CultureInfo.InvariantCulture, UnknownRevisionFormat, text.Trim()), null));
                return;
            }

            await StartFromAsync(good.Value, bad.Value);
        }
        catch (GitError error)
        {
            await dialogs.ShowErrorAsync(ErrorDialogRequest.FromException(CannotStartTitle, error));
        }
    }

    private static string? Validate(string text)
    {
        return string.IsNullOrWhiteSpace(text) ? PromptEmptyText : null;
    }
}
