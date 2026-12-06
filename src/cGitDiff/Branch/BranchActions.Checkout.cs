using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Picker;
using cGitDiff.Toasts;

namespace cGitDiff.Branch;

public sealed partial class BranchActions
{
    private const string CheckoutRemoteTitle = "Check out remote branch?";
    private const string CheckoutRemoteConfirm = "Create and switch";
    private const string CreateLocalTitle = "Create local branch?";
    private const string NameTakenConfirm = "Continue";
    private const int AnotherNameChoice = 0;
    private const int RetrackChoice = 1;

    private enum RemoteLocalStep
    {
        UseTracker,
        Create,
        Retrack,
    }

    /// <summary>How a remote branch gets its local branch: the one that already tracks it, a new one, or a same-named one set to track it.</summary>
    private sealed record RemoteLocalPlan(RemoteLocalStep Step, string LocalName);

    /// <summary>Checks the branch out; a refusal because of local changes offers to stash them around the checkout.</summary>
    public async Task CheckoutAsync(string name)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var result = await runner.RunWriteAsync($"Checkout {name}", true, token => branches.CheckoutAsync(repo, name, token));
        if (result.IsSuccess)
        {
            toasts.Success($"Switched to {name}.");
        }
    }

    /// <summary>Checks out the local branch that tracks the remote branch, or asks how to get one when the name is taken by a branch that tracks something else.</summary>
    public async Task CheckoutRemoteAsync(string remoteBranch)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var refs = refCache.Latest;
        if (await PlanLocalAsync(refs, remoteBranch, true) is not { } plan)
        {
            return;
        }

        switch (plan.Step)
        {
            case RemoteLocalStep.UseTracker:
                await CheckoutAsync(plan.LocalName);
                break;
            case RemoteLocalStep.Create:
                await TrackAsync(repo, refs, remoteBranch, plan.LocalName);
                break;
            case RemoteLocalStep.Retrack:
                await RetrackAsync(repo, remoteBranch, plan.LocalName);
                break;
        }
    }

    private static LocalBranchInfo? FindTrackingBranch(RepoRefs? refs, string remoteBranch, string preferredName)
    {
        return refs?.Branches
            .Where(branch => branch.Upstream == remoteBranch)
            .OrderBy(branch => branch.Name == preferredName ? 0 : 1)
            .ThenBy(branch => branch.Name, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    /// <summary>Asks only what is needed to get a local branch for the remote branch; null when the user cancelled.</summary>
    private async Task<RemoteLocalPlan?> PlanLocalAsync(RepoRefs? refs, string remoteBranch, bool checkout)
    {
        var localName = LocalNameOf(remoteBranch, refs);
        if (FindTrackingBranch(refs, remoteBranch, localName) is { } tracking)
        {
            return new RemoteLocalPlan(RemoteLocalStep.UseTracker, tracking.Name);
        }

        if (refs?.Branches.FirstOrDefault(branch => branch.Name == localName) is { } taken)
        {
            return await ResolveTakenNameAsync(refs, remoteBranch, taken, checkout);
        }

        return await ConfirmCreateAsync(remoteBranch, localName, checkout) ? new RemoteLocalPlan(RemoteLocalStep.Create, localName) : null;
    }

    private async Task<bool> ConfirmCreateAsync(string remoteBranch, string localName, bool checkout)
    {
        var request = checkout
            ? new ConfirmDialogRequest(CheckoutRemoteTitle, $"Create local branch {localName} tracking {remoteBranch} and switch to it?", CheckoutRemoteConfirm, CancelText)
            : new ConfirmDialogRequest(CreateLocalTitle, $"Create local branch {localName} tracking {remoteBranch}?", NewBranchConfirm, CancelText);
        return await dialogs.ConfirmAsync(request);
    }

    private async Task TrackAsync(RepoContext repo, RepoRefs? refs, string remoteBranch, string localName)
    {
        var result = await FetchThenRunAsync(repo, $"Checkout {remoteBranch}", true, FetchRequestFor(remoteBranch, refs), token => branches.CheckoutAndTrackAsync(repo, remoteBranch, localName, token));
        if (result.IsSuccess)
        {
            toasts.Success($"Switched to {localName}, tracking {remoteBranch}.");
        }
    }

    private async Task<RemoteLocalPlan?> ResolveTakenNameAsync(RepoRefs refs, string remoteBranch, LocalBranchInfo taken, bool checkout)
    {
        var follows = taken.Upstream is null ? "does not track anything" : $"tracks {taken.Upstream}";
        var retrackEffect = checkout ? " and is checked out" : string.Empty;
        var choices = new List<DialogChoice>
        {
            new("Create a new branch with another name", $"It will track {remoteBranch}; {taken.Name} stays as it is."),
            new($"Make {taken.Name} track {remoteBranch}", $"{taken.Name} stops following {taken.Upstream ?? "its current state"}{retrackEffect}."),
        };
        var request = new ChoiceDialogRequest(
            $"A branch named {taken.Name} already exists",
            $"{taken.Name} {follows}, not {remoteBranch}.",
            choices,
            AnotherNameChoice,
            NameTakenConfirm);
        var picked = await dialogs.ChooseAsync(request);
        if (picked == AnotherNameChoice)
        {
            var name = await PromptAnotherNameAsync(refs, remoteBranch, taken.Name, checkout);
            return name is null ? null : new RemoteLocalPlan(RemoteLocalStep.Create, name);
        }

        return picked == RetrackChoice ? new RemoteLocalPlan(RemoteLocalStep.Retrack, taken.Name) : null;
    }

    private async Task<string?> PromptAnotherNameAsync(RepoRefs refs, string remoteBranch, string takenName, bool checkout)
    {
        var existing = refs.Branches.Select(branch => branch.Name).ToList();
        var suggestion = $"{RemoteOf(remoteBranch, refs)}-{takenName}";
        var confirm = checkout ? CheckoutRemoteConfirm : NewBranchConfirm;
        var prompt = new PromptDialogRequest("New branch name", $"Name of the branch that will track {remoteBranch}", suggestion, confirm, text => BranchNameRules.Validate(text, existing));
        return await dialogs.PromptTextAsync(prompt);
    }

    private async Task RetrackAsync(RepoContext repo, string remoteBranch, string localName)
    {
        var result = await runner.RunWriteAsync(
            $"Checkout {localName}",
            true,
            async token =>
            {
                await branches.SetUpstreamAsync(repo, localName, remoteBranch, token);
                await branches.CheckoutAsync(repo, localName, token);
            });
        if (result.IsSuccess)
        {
            toasts.Success($"Switched to {localName}, now tracking {remoteBranch}.");
        }
    }
}
