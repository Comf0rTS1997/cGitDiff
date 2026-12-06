using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Toasts;

namespace cGitDiff.Branch;

public sealed partial class BranchActions
{
    private const string RemoteHeadName = "HEAD";

    public Task MergeIntoCurrentAsync(string? preselected)
    {
        return IntegrateAsync(BranchIntegrateKind.Merge, preselected);
    }

    public Task RebaseCurrentOntoAsync(string? preselected)
    {
        return IntegrateAsync(BranchIntegrateKind.Rebase, preselected);
    }

    private async Task IntegrateAsync(BranchIntegrateKind kind, string? preselected)
    {
        if (workspace.Repo is not { } repo || refCache.Latest is not { } refs)
        {
            return;
        }

        var current = refs.Head.BranchName;
        var dialog = new BranchIntegrateDialogViewModel(kind, current, IntegrationTargets(refs, current), preselected);
        if (!await dialogs.ShowCustomAsync(new CustomDialogRequest(dialog.Title, dialog, dialog.ConfirmText, CancelText)))
        {
            return;
        }

        var target = dialog.SelectedTarget!;
        var action = kind == BranchIntegrateKind.Merge ? $"merge {target} into it" : $"rebase it onto {target}";
        if (current is not null && !await safety.ConfirmProtectedBranchAsync(current, action))
        {
            return;
        }

        var outcome = kind == BranchIntegrateKind.Merge
            ? await RunIntegrationAsync($"Merge {target}", token => merges.MergeAsync(repo, target, dialog.Mode, token))
            : await RunIntegrationAsync($"Rebase onto {target}", token => merges.RebaseAsync(repo, target, token));
        ReportIntegration(kind, target, dialog.Mode, outcome);
    }

    private static List<string> IntegrationTargets(RepoRefs refs, string? current)
    {
        var locals = refs.Branches.Select(branch => branch.Name).Where(name => name != current);
        var remotes = refs.RemoteBranches.Where(remote => remote.BranchName != RemoteHeadName).Select(remote => remote.Name);
        return locals.Concat(remotes).ToList();
    }

    private async Task<MergeOperationOutcome?> RunIntegrationAsync(string label, Func<CancellationToken, Task<MergeOperationOutcome>> work)
    {
        var request = new OperationRequest<MergeOperationOutcome>(label, (_, token) => work(token), RepoChangeFlags.All)
        {
            OfferAutostash = true,
        };

        var result = await runner.RunAsync(request);
        return result.IsSuccess ? result.Value : null;
    }

    private const string UndoLabel = "Undo";

    private void ReportIntegration(BranchIntegrateKind kind, string target, MergeMode mode, MergeOperationOutcome? outcome)
    {
        var verb = kind == BranchIntegrateKind.Merge ? "Merged" : "Rebased onto";
        switch (outcome)
        {
            case MergeOperationOutcome.Completed when kind == BranchIntegrateKind.Merge && mode == MergeMode.Squash:
                toasts.Info($"Squashed {target} into your changes. Write a message and commit.");
                break;
            case MergeOperationOutcome.Completed:
                toasts.Show(ToastKind.Success, $"{verb} {target}.", new ToastAction(UndoLabel, () => _ = undo.UndoLastAsync()));
                break;
            case MergeOperationOutcome.Stopped:
                toasts.Warning($"{kind} stopped on conflicts. Resolve them, then continue.");
                break;
            case MergeOperationOutcome.NothingToDo:
                toasts.Info("Already up to date.");
                break;
        }
    }
}
