using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;

namespace cGitDiff.Core.Bisect;

/// <summary>Stashes local changes when a bisect starts and puts them back when it ends, keeping the stash whenever that is not safe.</summary>
public sealed class BisectAutostash
{
    private const string StashMessage = "cGitDiff bisect autostash";
    private const string MarkerFile = "cgitdiff-bisect-autostash";
    private const int NewestStashIndex = 0;
    private const string OperationUnfinishedText = "Your changes are kept in the stash list until the unfinished operation is done; pop them afterwards.";
    private const string RestoreConflictText = "Putting your changes back hit conflicts; they are kept in the stash list.";
    private const string RestoreFailedText = "Your changes could not be put back and are kept in the stash list";

    private static readonly BisectStashRestore NothingToRestore = new(BisectStashOutcome.NotUsed, null);

    private readonly IStashService stashes;
    private readonly RepoStateReader states;

    public BisectAutostash(IStashService stashes, RepoStateReader states)
    {
        this.stashes = stashes;
        this.states = states;
    }

    /// <summary>Stashes everything, untracked files included, and remembers the stash; false when there was nothing to stash.</summary>
    public async Task<bool> StashAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        // A marker still here belongs to a bisect that ended outside the app, and its stash must not be popped for this one.
        File.Delete(MarkerPath(repo));
        var request = new StashPushRequest(StashMessage, true, false, false, []);

        if (!await stashes.PushAsync(repo, request, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        IReadOnlyList<StashEntry> entries = await stashes.ListAsync(repo, cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(MarkerPath(repo), entries[NewestStashIndex].Id.ToString(), cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>Pops the stash made at the start, if any, and says what became of it.</summary>
    public async Task<BisectStashRestore> RestoreAsync(RepoContext repo)
    {
        string? remembered = await RepoFiles.ReadTrimmedAsync(MarkerPath(repo), CancellationToken.None).ConfigureAwait(false);

        if (remembered is null || !GitObjectId.TryParse(remembered, out GitObjectId id))
        {
            return NothingToRestore;
        }

        File.Delete(MarkerPath(repo));
        RepoState state = await states.ReadAsync(repo, CancellationToken.None).ConfigureAwait(false);

        if (state.IsInProgress)
        {
            return new BisectStashRestore(BisectStashOutcome.KeptFailed, OperationUnfinishedText);
        }

        return await PopAsync(repo, id).ConfigureAwait(false);
    }

    private static string MarkerPath(RepoContext repo)
    {
        return Path.Combine(repo.GitDir, MarkerFile);
    }

    private async Task<BisectStashRestore> PopAsync(RepoContext repo, GitObjectId id)
    {
        try
        {
            MergeOperationOutcome outcome = await stashes.PopAsync(repo, id, StashRestoreMode.WithIndex, CancellationToken.None).ConfigureAwait(false);
            return outcome == MergeOperationOutcome.Stopped
                ? new BisectStashRestore(BisectStashOutcome.KeptConflict, RestoreConflictText)
                : new BisectStashRestore(BisectStashOutcome.Restored, null);
        }
        catch (GitError error)
        {
            return await IsStillListedAsync(repo, id).ConfigureAwait(false)
                ? new BisectStashRestore(BisectStashOutcome.KeptFailed, $"{RestoreFailedText}: {error.Message}")
                : NothingToRestore;
        }
    }

    // A stash somebody else already applied or dropped leaves nothing to put back, which is not a failure.
    private async Task<bool> IsStillListedAsync(RepoContext repo, GitObjectId id)
    {
        IReadOnlyList<StashEntry> entries = await stashes.ListAsync(repo, CancellationToken.None).ConfigureAwait(false);
        return entries.Any(entry => entry.Id == id);
    }
}
