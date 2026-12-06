using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Safety;
using cGitDiff.Toasts;

namespace cGitDiff.Branch;

public sealed partial class BranchActions
{
    private enum PushOutcome
    {
        Pushed,
        Rejected,
    }

    /// <summary>Pushes any local branch; a branch without an upstream is published to the remote and set to track it.</summary>
    public async Task PushAsync(string branchName)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var refs = refCache.Latest;
        var upstream = refs?.Branches.FirstOrDefault(branch => branch.Name == branchName)?.Upstream;
        var remote = upstream is null ? ChooseRemote(refs) : RemoteOf(upstream, refs);
        if (upstream is null && !await ConfirmPublishAsync(branchName, remote))
        {
            return;
        }

        var request = new SyncPushRequest(remote, branchName, upstream is null, false, false) { Destination = SyncPushDestination.For(branchName, upstream, remote) };
        var result = await runner.RunAsync(new OperationRequest<PushOutcome>($"Push {branchName}", (progress, token) => TryPushAsync(repo, request, progress, token), RepoChangeFlags.Refs));
        if (!result.IsSuccess)
        {
            return;
        }

        if (result.Value == PushOutcome.Rejected)
        {
            await OfferForcePushAsync(repo, request);
            return;
        }

        toasts.Success($"Pushed {branchName} to {remote}.");
    }

    // A hook or LFS lock refusal is not fixed by forcing, so only the two history-divergence reasons offer a force push.
    private static bool IsRefusedForDivergence(GitError error)
    {
        return SyncPushRejection.TryParse(error, out var rejection)
            && rejection.Reason is SyncPushRejectionReason.NonFastForward or SyncPushRejectionReason.StaleLease;
    }

    private static string ChooseRemote(RepoRefs? refs)
    {
        var remotes = refs?.RemoteBranches.Select(remote => remote.Remote).Distinct().ToList() ?? [];
        return remotes.Contains(DefaultRemote) || remotes.Count == 0 ? DefaultRemote : remotes[0];
    }

    private async Task<bool> ConfirmPublishAsync(string branchName, string remote)
    {
        var message = $"{branchName} has no upstream. Push it to {remote}/{branchName} and track it?";
        return await dialogs.ConfirmAsync(new ConfirmDialogRequest("Publish branch?", message, "Publish", CancelText));
    }

    private async Task<PushOutcome> TryPushAsync(RepoContext repo, SyncPushRequest request, IProgress<GitProgress> progress, CancellationToken cancellationToken)
    {
        try
        {
            await sync.PushAsync(repo, request, progress, cancellationToken);
            return PushOutcome.Pushed;
        }
        catch (GitError error) when (IsRefusedForDivergence(error))
        {
            return PushOutcome.Rejected;
        }
    }

    private async Task OfferForcePushAsync(RepoContext repo, SyncPushRequest rejected)
    {
        var consequence = $"{rejected.Remote}/{rejected.Branch} has commits that {rejected.Branch} does not, for example after a rebase. Force push with lease replaces it with your {rejected.Branch}, but refuses while the remote has commits you have not integrated.";
        var request = new DangerDialogRequest("Force push with lease?", consequence, "Force push", CancelText);
        if (!await safety.ConfirmProtectedBranchAsync(rejected.Branch, "force-push it") || !await safety.ConfirmDestructiveAsync(SafetyAction.ForcePush, request))
        {
            return;
        }

        var forced = rejected with { SetUpstream = false, ForceWithLease = true };
        var result = await runner.RunAsync(new OperationRequest<PushOutcome>($"Force push {rejected.Branch}", (progress, token) => TryPushAsync(repo, forced, progress, token), RepoChangeFlags.Refs));
        if (!result.IsSuccess)
        {
            return;
        }

        if (result.Value == PushOutcome.Rejected)
        {
            await ReportLeaseRefusalAsync(rejected);
            return;
        }

        toasts.Success($"Force pushed {rejected.Branch} with lease.");
    }

    private async Task ReportLeaseRefusalAsync(SyncPushRequest refused)
    {
        var message = $"{refused.Remote}/{refused.Branch} changed since your last fetch, or has commits you have not integrated. Nothing was overwritten. Fetch, look at what is new, integrate it, then push again.";
        await dialogs.ShowErrorAsync(new ErrorDialogRequest("Force push refused", message, null));
    }
}
