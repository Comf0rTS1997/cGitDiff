using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Stash;

/// <summary>Finds a stash by its commit id, because its index changes whenever another stash is made or dropped.</summary>
public static class StashById
{
    private const string GoneMessage = "That stash is gone: it was applied, dropped or moved by something else. Reload the stash list.";

    public static async Task<int> RequireIndexAsync(IStashService stashes, RepoContext repo, GitObjectId stash, CancellationToken cancellationToken)
    {
        IReadOnlyList<StashEntry> entries = await stashes.ListAsync(repo, cancellationToken).ConfigureAwait(false);

        foreach (StashEntry entry in entries)
        {
            if (entry.Id == stash)
            {
                return entry.Index;
            }
        }

        throw new GitError([], GitError.NotStartedExitCode, string.Empty, GoneMessage);
    }
}
