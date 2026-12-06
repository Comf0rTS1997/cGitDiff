using cGitDiff.Core.Branch;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Toasts;

namespace cGitDiff.Branch;

public sealed partial class BranchActions
{
    /// <summary>The local branch that tracks the remote branch in the last read refs, for menus that are built synchronously.</summary>
    public LocalBranchInfo? TrackingBranchOf(string remoteBranch)
    {
        var refs = refCache.Latest;
        return FindTrackingBranch(refs, remoteBranch, LocalNameOf(remoteBranch, refs));
    }

    /// <summary>Returns the local branch that tracks the remote branch, creating it from a fresh fetch when needed; null when cancelled or failed.</summary>
    public async Task<string?> EnsureLocalAsync(string remoteBranch)
    {
        if (workspace.Repo is not { } repo)
        {
            return null;
        }

        var refs = refCache.Latest;
        if (await PlanLocalAsync(refs, remoteBranch, false) is not { } plan)
        {
            return null;
        }

        if (plan.Step == RemoteLocalStep.UseTracker)
        {
            return plan.LocalName;
        }

        var done = plan.Step == RemoteLocalStep.Create
            ? await CreateTrackingAsync(repo, refs, remoteBranch, plan.LocalName)
            : await RetrackOnlyAsync(repo, remoteBranch, plan.LocalName);
        return done ? plan.LocalName : null;
    }

    // The server may have moved or dropped the branch since the last fetch, so the new local branch starts from what is there now.
    private static SyncFetchRequest FetchRequestFor(string remoteBranch, RepoRefs? refs)
    {
        return new SyncFetchRequest(RemoteOf(remoteBranch, refs), false) { Branch = LocalNameOf(remoteBranch, refs) };
    }

    private Task<OperationRunResult<bool>> FetchThenRunAsync(RepoContext repo, string label, bool offerAutostash, SyncFetchRequest fetch, Func<CancellationToken, Task> work)
    {
        var request = new OperationRequest<bool>(
            label,
            async (progress, token) =>
            {
                await sync.FetchAsync(repo, fetch, progress, token);
                await work(token);
                return true;
            },
            RepoChangeFlags.All)
        {
            OfferAutostash = offerAutostash,
        };

        return runner.RunAsync(request);
    }

    // The ref cache is read again inside the operation so the dialog that follows already lists the branch.
    private async Task<bool> CreateTrackingAsync(RepoContext repo, RepoRefs? refs, string remoteBranch, string localName)
    {
        var result = await FetchThenRunAsync(
            repo,
            $"Create branch {localName}",
            false,
            FetchRequestFor(remoteBranch, refs),
            async token =>
            {
                await branches.CreateAsync(repo, localName, remoteBranch, BranchTrackMode.Track, false, token);
                await refCache.RefreshAsync(repo, token);
            });
        if (result.IsSuccess)
        {
            toasts.Success($"Created {localName}, tracking {remoteBranch}.");
        }

        return result.IsSuccess;
    }

    private async Task<bool> RetrackOnlyAsync(RepoContext repo, string remoteBranch, string localName)
    {
        var result = await runner.RunWriteAsync(
            $"Track {remoteBranch}",
            false,
            async token =>
            {
                await branches.SetUpstreamAsync(repo, localName, remoteBranch, token);
                await refCache.RefreshAsync(repo, token);
            });
        if (result.IsSuccess)
        {
            toasts.Success($"{localName} now tracks {remoteBranch}.");
        }

        return result.IsSuccess;
    }
}
