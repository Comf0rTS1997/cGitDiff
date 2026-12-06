using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Stash;

/// <summary>Stashes around an action and restores afterwards, keeping the stash whenever restoring is not safe.</summary>
public sealed class StashAutostashService : IStashAutostashService
{
    private const string StashMessage = "cGitDiff autostash";
    private const string MarkerFile = "cgitdiff-autostash";
    private const int NewestStashIndex = 0;
    private const int KeptExitCode = 1;
    private const string OperationUnfinishedText = "Your changes are kept in the stash list until the unfinished operation is done; pop them afterwards.";
    private const string RestoreConflictText = "Restoring your changes hit conflicts; they are kept in the stash list.";
    private const string IndexRefusedText = "git could not put the staged changes back; apply the stash from the stash picker without them";
    private const string NotLocatedText ="Your changes were stashed but the new stash could not be found again; look for it in the stash list.";

    private readonly IStashService stashes;
    private readonly RepoStateReader states;

    public StashAutostashService(IStashService stashes, RepoStateReader states)
    {
        this.stashes = stashes;
        this.states = states;
    }

    public async Task<StashAutostashOutcome> StashAroundAsync(RepoContext repo, Func<Task> action, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await ForgetStaleMarkerAsync(repo).ConfigureAwait(false);
        var request = new StashPushRequest(StashMessage, true, false, false, []);

        // Once the stash exists a cancel must not skip the restore, so nothing from here on observes the token.
        if (!await stashes.PushAsync(repo, request, CancellationToken.None).ConfigureAwait(false))
        {
            await action().ConfigureAwait(false);
            return StashAutostashOutcome.NothingToStash;
        }

        GitObjectId created = await ReadCreatedAsync(repo).ConfigureAwait(false);
        return await RunThenRestoreAsync(repo, action, created).ConfigureAwait(false);
    }

    // The operation is already over when this runs, so a cancel must not leave the changes in the stash.
    public async Task<StashAutostashOutcome> RestoreKeptAsync(RepoContext repo)
    {
        string? remembered = await RepoFiles.ReadTrimmedAsync(MarkerPath(repo), CancellationToken.None).ConfigureAwait(false);

        if (remembered is null || !GitObjectId.TryParse(remembered, out GitObjectId id))
        {
            return StashAutostashOutcome.NothingToStash;
        }

        RepoState state = await states.ReadAsync(repo, CancellationToken.None).ConfigureAwait(false);

        if (state.IsInProgress)
        {
            return StashAutostashOutcome.KeptForUnfinishedOperation;
        }

        File.Delete(MarkerPath(repo));
        IReadOnlyList<StashEntry> entries = await stashes.ListAsync(repo, CancellationToken.None).ConfigureAwait(false);

        if (!entries.Any(entry => entry.Id == id))
        {
            return StashAutostashOutcome.NothingToStash;
        }

        RestoreResult result = await PopAsync(repo, id).ConfigureAwait(false);
        return result.Failure is null ? result.Outcome : throw new GitError([], KeptExitCode, result.Failure, result.Failure);
    }

    private async Task<GitObjectId> ReadCreatedAsync(RepoContext repo)
    {
        IReadOnlyList<StashEntry> entries = await stashes.ListAsync(repo, CancellationToken.None).ConfigureAwait(false);

        if (entries.Count == 0)
        {
            throw new GitError([], KeptExitCode, NotLocatedText, NotLocatedText);
        }

        return entries[NewestStashIndex].Id;
    }

    private async Task<StashAutostashOutcome> RunThenRestoreAsync(RepoContext repo, Func<Task> action, GitObjectId created)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception actionError)
        {
            RestoreResult afterFailure = await TryRestoreAsync(repo, created).ConfigureAwait(false);
            string? note = afterFailure.Failure ?? (afterFailure.Outcome == StashAutostashOutcome.KeptForUnfinishedOperation ? OperationUnfinishedText : null);

            if (note is not null && actionError is GitError gitError)
            {
                throw new GitError(gitError.Args, gitError.ExitCode, gitError.Stderr, $"{gitError.Message} {note}");
            }

            throw;
        }

        RestoreResult result = await TryRestoreAsync(repo, created).ConfigureAwait(false);

        if (result.Failure is not null)
        {
            throw new GitError([], KeptExitCode, result.Failure, result.Failure);
        }

        return result.Outcome;
    }

    private async Task<RestoreResult> TryRestoreAsync(RepoContext repo, GitObjectId created)
    {
        RepoState state = await states.ReadAsync(repo, CancellationToken.None).ConfigureAwait(false);

        if (state.IsInProgress)
        {
            await File.WriteAllTextAsync(MarkerPath(repo), created.ToString(), CancellationToken.None).ConfigureAwait(false);
            return new RestoreResult(StashAutostashOutcome.KeptForUnfinishedOperation, null);
        }

        return await PopAsync(repo, created).ConfigureAwait(false);
    }

    private async Task<RestoreResult> PopAsync(RepoContext repo, GitObjectId id)
    {
        try
        {
            MergeOperationOutcome outcome = await stashes.PopAsync(repo, id, StashRestoreMode.WithIndex, CancellationToken.None).ConfigureAwait(false);
            return outcome == MergeOperationOutcome.Stopped
                ? new RestoreResult(StashAutostashOutcome.Restored, RestoreConflictText)
                : new RestoreResult(StashAutostashOutcome.Restored, null);
        }
        catch (GitError error)
        {
            string reason = StashApplyFailure.IsIndexRefused(error) ? IndexRefusedText : error.Message;
            return new RestoreResult(StashAutostashOutcome.Restored, $"Your stashed changes were not put back ({reason}). They are still in the stash list.");
        }
    }

    private async Task ForgetStaleMarkerAsync(RepoContext repo)
    {
        // A marker is only meaningful while its operation is unfinished; one left behind belongs to something finished outside the app.
        if (File.Exists(MarkerPath(repo)) && !(await states.ReadAsync(repo, CancellationToken.None).ConfigureAwait(false)).IsInProgress)
        {
            File.Delete(MarkerPath(repo));
        }
    }

    private static string MarkerPath(RepoContext repo)
    {
        return Path.Combine(repo.GitDir, MarkerFile);
    }

    // Outcome only means something when Failure is null.
    private readonly record struct RestoreResult(StashAutostashOutcome Outcome, string? Failure);
}
