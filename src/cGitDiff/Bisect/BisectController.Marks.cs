using System.Globalization;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Operations;
using cGitDiff.Toasts;

namespace cGitDiff.Bisect;

public sealed partial class BisectController
{
    private const string MarkLabelFormat = "Mark {0}";
    private const string EndLabel = "End bisect";
    private const string RestoreLabel = "Restore stashed changes";

    /// <summary>Marks a commit still in range; a null rev, or the commit under test, marks the checked-out commit.</summary>
    public async Task MarkAsync(BisectVerdict verdict, GitObjectId? rev)
    {
        if (workspace.Repo is not { } repo || session.State is not { IsTesting: true } current)
        {
            return;
        }

        GitObjectId? target = rev == current.Test ? null : rev;
        string label = string.Format(CultureInfo.InvariantCulture, MarkLabelFormat, BisectText.VerdictWord(verdict));
        var request = new OperationRequest<BisectState>(label, (_, token) => service.MarkAsync(repo, verdict, target, token), RepoChangeFlags.All);
        OperationRunResult<BisectState> result = await RunAsync(request);

        if (result.IsSuccess)
        {
            await ShowThenApplyAsync(result.Value!);
            ReportMark(verdict, result.Value!);
        }
    }

    /// <summary>Resets the bisect, goes back to where it started and says what became of the stashed changes.</summary>
    public async Task EndAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var request = new OperationRequest<BisectEndResult>(EndLabel, (_, token) => service.EndAsync(repo, token), RepoChangeFlags.All) { OfferAutostash = true };
        OperationRunResult<BisectEndResult> result = await RunAsync(request);

        if (!result.IsSuccess)
        {
            return;
        }

        BisectEndResult ended = result.Value!;
        Apply(null);
        toasts.Info(BisectText.Ended(ended.Branch));

        if (ended.StashNote is { } note)
        {
            toasts.Warning(note);
        }
    }

    /// <summary>Puts the stashed changes back when a refresh finds the bisect ended outside the app, as ending it here would.</summary>
    private async Task RestoreAfterOutsideEndAsync(RepoContext repo)
    {
        toasts.Info(BisectText.EndedOutside);
        var request = new OperationRequest<BisectStashRestore>(RestoreLabel, (_, token) => service.RestoreStashAsync(repo, token), RepoChangeFlags.All);
        OperationRunResult<BisectStashRestore> result = await RunAsync(request);

        if (!result.IsSuccess)
        {
            return;
        }

        BisectStashRestore restore = result.Value!;

        if (restore.Outcome == BisectStashOutcome.Restored)
        {
            toasts.Info(BisectText.StashRestored);
        }
        else if (restore.Note is { } note)
        {
            toasts.Warning(note);
        }
    }

    /// <summary>Shows the commit the bisect talks about before the state is applied, so History keeps it selected through its own reload.</summary>
    private async Task ShowThenApplyAsync(BisectState state)
    {
        await ShowCommitAsync(state.Focus);
        Apply(state);
    }

    private void ReportMark(BisectVerdict verdict, BisectState state)
    {
        switch (state.Phase)
        {
            case BisectPhase.FirstBadFound:
                toasts.Success(BisectText.Found(state.Bad));
                break;
            case BisectPhase.SkippedOnly:
                toasts.Warning(BisectText.SkippedOnlyToast);
                break;
            default:
                toasts.Info(BisectText.Marked(verdict, state.Test));
                break;
        }
    }
}
