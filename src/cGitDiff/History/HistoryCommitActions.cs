using cGitDiff.Core.Branch;
using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Tag;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Platform;
using cGitDiff.Reflog;
using cGitDiff.Safety;
using cGitDiff.Toasts;

namespace cGitDiff.History;

/// <summary>Everything a commit menu or the details pane can do to a commit; each action asks first where it must and reports through the shared runner.</summary>
public sealed class HistoryCommitActions
{
    private const string UndoLabel = "Undo";

    private readonly IBranchService branches;
    private readonly ITagService tags;
    private readonly IMergeService merges;
    private readonly IRepoRefService refs;
    private readonly IOperationRunner runner;
    private readonly ISafetyGuard safety;
    private readonly IDialogService dialogs;
    private readonly IToastService toasts;
    private readonly IPlatformClipboardService clipboard;
    private readonly IPlatformExternalLauncher launcher;
    private readonly ReflogUndoActions undo;

    public HistoryCommitActions(
        IBranchService branches,
        ITagService tags,
        IMergeService merges,
        IRepoRefService refs,
        IOperationRunner runner,
        ISafetyGuard safety,
        IDialogService dialogs,
        IToastService toasts,
        IPlatformClipboardService clipboard,
        IPlatformExternalLauncher launcher,
        ReflogUndoActions undo)
    {
        this.branches = branches;
        this.tags = tags;
        this.merges = merges;
        this.refs = refs;
        this.runner = runner;
        this.safety = safety;
        this.dialogs = dialogs;
        this.toasts = toasts;
        this.clipboard = clipboard;
        this.launcher = launcher;
        this.undo = undo;
    }

    public async Task CheckoutAsync(HistoryCommitTarget stale)
    {
        if (await FreshAsync(stale) is not { } target)
        {
            return;
        }

        string? branch = BranchToCheckOut(target);

        if (branch is null && target.IsHead)
        {
            toasts.Info($"HEAD is already at {target.ShortSha}");
            return;
        }

        if (branch is not null)
        {
            await CheckoutBranchAsync(target, branch);
            return;
        }

        var question = new ConfirmDialogRequest(
            "Check out in detached HEAD?",
            $"No branch points at {target.ShortSha} {target.Subject}. You can look around and commit, but new commits will not be on a branch until you create one.",
            "Detach HEAD",
            "Cancel");

        if (!await dialogs.ConfirmAsync(question))
        {
            return;
        }

        var request = new OperationRequest<bool>($"Checking out {target.ShortSha}", async (_, token) => await DetachAsync(target, token), RepoChangeFlags.All) { OfferAutostash = true };
        await runner.RunAsync(request);
    }

    public async Task CherryPickAsync(HistoryCommitTarget stale)
    {
        if (await FreshAsync(stale) is not { } target || !await ConfirmProtectedAsync(target, $"cherry-pick {target.ShortSha} onto it"))
        {
            return;
        }

        var request = new OperationRequest<MergeOperationOutcome>($"Cherry-picking {target.ShortSha}", (_, token) => merges.CherryPickAsync(target.Repo, target.Id, token), RepoChangeFlags.All) { OfferAutostash = true };
        ReportOutcome(await runner.RunAsync(request), $"Cherry-picked {target.ShortSha}", "Cherry-pick", false);
    }

    public async Task RevertAsync(HistoryCommitTarget stale)
    {
        if (await FreshAsync(stale) is not { } target)
        {
            return;
        }

        var question = new ConfirmDialogRequest("Revert this commit?", $"Creates a new commit that undoes {target.ShortSha} {target.Subject}.", "Revert", "Cancel");

        if (!await dialogs.ConfirmAsync(question) || !await ConfirmProtectedAsync(target, $"revert {target.ShortSha} on it"))
        {
            return;
        }

        var request = new OperationRequest<MergeOperationOutcome>($"Reverting {target.ShortSha}", (_, token) => merges.RevertAsync(target.Repo, target.Id, token), RepoChangeFlags.All) { OfferAutostash = true };
        ReportOutcome(await runner.RunAsync(request), $"Reverted {target.ShortSha}", "Revert", false);
    }

    public async Task ResetAsync(HistoryCommitTarget stale, MergeResetMode mode)
    {
        if (await FreshAsync(stale) is not { } target || !await ConfirmProtectedAsync(target, $"move it to {target.ShortSha} with a {mode.ToString().ToLowerInvariant()} reset"))
        {
            return;
        }

        if (mode == MergeResetMode.Hard && !await ConfirmHardResetAsync(target))
        {
            return;
        }

        var request = new OperationRequest<bool>($"Resetting to {target.ShortSha}", async (_, token) => await ResetCoreAsync(target, mode, token), RepoChangeFlags.All);
        OperationRunResult<bool> result = await runner.RunAsync(request);

        if (result.IsSuccess)
        {
            ShowDoneWithUndo($"{target.BranchLabel} reset to {target.ShortSha}");
        }
    }

    public async Task RebaseOntoAsync(HistoryCommitTarget stale)
    {
        if (await FreshAsync(stale) is not { } target || !await ConfirmProtectedAsync(target, $"rebase it onto {target.ShortSha}"))
        {
            return;
        }

        var request = new OperationRequest<MergeOperationOutcome>($"Rebasing onto {target.ShortSha}", (_, token) => merges.RebaseAsync(target.Repo, target.Id.ToString(), token), RepoChangeFlags.All) { OfferAutostash = true };
        ReportOutcome(await runner.RunAsync(request), $"Rebased {target.BranchLabel} onto {target.ShortSha}", "Rebase", true);
    }

    public async Task CreateTagAsync(HistoryCommitTarget target)
    {
        var existing = target.Refs.Refs.Tags.Select(tag => tag.Name).ToHashSet(StringComparer.Ordinal);
        var content = new HistoryTagDialogViewModel($"{target.ShortSha} {target.Subject}", existing);

        if (!await dialogs.ShowCustomAsync(new CustomDialogRequest("Create tag", content, "Create tag", "Cancel")))
        {
            return;
        }

        var request = new OperationRequest<bool>($"Creating tag {content.Name}", async (_, token) => await CreateTagCoreAsync(target, content, token), RepoChangeFlags.Refs);
        OperationRunResult<bool> result = await runner.RunAsync(request);

        if (result.IsSuccess)
        {
            toasts.Success($"Tag {content.Name} created at {target.ShortSha}");
        }
    }

    public void CopySha(HistoryCommitTarget target)
    {
        clipboard.SetText(target.Id.ToString());
        toasts.Info($"Copied {target.ShortSha}");
    }

    public void CopyMessage(HistoryCommitTarget target, string message)
    {
        clipboard.SetText(message);
        toasts.Info("Copied the commit message");
    }

    public void OpenOnRemote(HistoryCommitTarget target)
    {
        if (target.Remote is null)
        {
            toasts.Warning("This repository has no remote on a known hosting service.");
            return;
        }

        if (!launcher.TryOpenUri(target.Remote.CommitUri(target.Id)))
        {
            toasts.Error("The commit page could not be opened.");
        }
    }

    /// <summary>Reads the branches again, because the window may have been open since before another branch was checked out.</summary>
    private async Task<HistoryCommitTarget?> FreshAsync(HistoryCommitTarget stale)
    {
        try
        {
            RepoRefs current = await refs.GetRefsAsync(stale.Repo, CancellationToken.None);
            return stale with { Refs = HistoryRefIndex.Build(current, [], stale.Repo) };
        }
        catch (GitError ex)
        {
            await dialogs.ShowErrorAsync(ErrorDialogRequest.FromException("Could not read the branches", ex));
            return null;
        }
    }

    private static string? BranchToCheckOut(HistoryCommitTarget target)
    {
        return target.Refs.Refs.Branches.FirstOrDefault(branch => branch.Id == target.Id && (branch.IsCurrent || branch.WorktreePath is null))?.Name;
    }

    private async Task CheckoutBranchAsync(HistoryCommitTarget target, string branch)
    {
        if (branch == target.CurrentBranch)
        {
            toasts.Info($"{branch} is already checked out");
            return;
        }

        var request = new OperationRequest<bool>($"Checking out {branch}", async (_, token) => await CheckoutBranchCoreAsync(target, branch, token), RepoChangeFlags.All) { OfferAutostash = true };
        await runner.RunAsync(request);
    }

    private async Task<bool> CheckoutBranchCoreAsync(HistoryCommitTarget target, string branch, CancellationToken cancellationToken)
    {
        await branches.CheckoutAsync(target.Repo, branch, cancellationToken);
        return true;
    }

    private async Task<bool> DetachAsync(HistoryCommitTarget target, CancellationToken cancellationToken)
    {
        await branches.CheckoutDetachedAsync(target.Repo, target.Id.ToString(), cancellationToken);
        return true;
    }

    private async Task<bool> ResetCoreAsync(HistoryCommitTarget target, MergeResetMode mode, CancellationToken cancellationToken)
    {
        await merges.ResetAsync(target.Repo, target.Id.ToString(), mode, cancellationToken);
        return true;
    }

    private async Task<bool> CreateTagCoreAsync(HistoryCommitTarget target, HistoryTagDialogViewModel content, CancellationToken cancellationToken)
    {
        string revision = target.Id.ToString();

        if (content.IsAnnotated)
        {
            await tags.CreateAnnotatedAsync(target.Repo, content.Name, revision, content.Message.Trim(), cancellationToken);
            return true;
        }

        await tags.CreateLightweightAsync(target.Repo, content.Name, revision, cancellationToken);
        return true;
    }

    private async Task<bool> ConfirmProtectedAsync(HistoryCommitTarget target, string actionText)
    {
        return target.CurrentBranch is not { } branch || await safety.ConfirmProtectedBranchAsync(branch, actionText);
    }

    private async Task<bool> ConfirmHardResetAsync(HistoryCommitTarget target)
    {
        var request = new DangerDialogRequest(
            $"Reset {target.BranchLabel} to {target.ShortSha} (hard)?",
            "Moves the branch and overwrites staged and working files. Uncommitted changes are lost.",
            "Reset hard",
            "Cancel");

        return await safety.ConfirmDestructiveAsync(SafetyAction.HardReset, request);
    }

    private void ShowDoneWithUndo(string text)
    {
        toasts.Show(ToastKind.Success, text, new ToastAction(UndoLabel, () => _ = undo.UndoLastAsync()));
    }

    private void ReportOutcome(OperationRunResult<MergeOperationOutcome> result, string doneText, string operation, bool offersUndo)
    {
        if (!result.IsSuccess)
        {
            return;
        }

        switch (result.Value)
        {
            case MergeOperationOutcome.Completed when offersUndo:
                ShowDoneWithUndo(doneText);
                break;
            case MergeOperationOutcome.Completed:
                toasts.Success(doneText);
                break;
            case MergeOperationOutcome.Stopped:
                toasts.Warning($"{operation} stopped: resolve the conflicts, then continue or abort.");
                break;
            default:
                toasts.Info($"{operation}: nothing to do.");
                break;
        }
    }
}
