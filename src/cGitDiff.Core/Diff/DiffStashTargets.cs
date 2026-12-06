using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Diff;

/// <summary>Picks the third parent of a stash, by commit id or by index, for a path that is one of its untracked files, because the stash commit itself does not hold them.</summary>
internal static class DiffStashTargets
{
    private const int MissingExitCode = 1;

    public static async Task<DiffTarget> ForPathAsync(IGitClientFactory clients, RepoContext repo, DiffTarget target, string path, CancellationToken cancellationToken)
    {
        GitObjectId? stash = await StashOfAsync(clients, repo, target, cancellationToken).ConfigureAwait(false);

        if (stash is not { } id)
        {
            return target;
        }

        string spec = $"{DiffTargetRevisions.UntrackedTree(id)}:{path}";
        GitRequest request = repo.ReadRequest("rev-parse", "--verify", "--quiet", spec) with { AcceptedExitCodes = [MissingExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? new DiffTarget.StashUntracked(id) : target;
    }

    // An index-based stash target names the stash by position, so it is turned into the commit id once and used for the rest of the call.
    private static async Task<GitObjectId?> StashOfAsync(IGitClientFactory clients, RepoContext repo, DiffTarget target, CancellationToken cancellationToken)
    {
        if (target is DiffTarget.StashCommit commit)
        {
            return commit.Id;
        }

        if (target is not DiffTarget.StashChanges changes)
        {
            return null;
        }

        GitRequest request = repo.ReadRequest("rev-parse", "--verify", "--quiet", $"stash@{{{changes.Index}}}") with { AcceptedExitCodes = [MissingExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 && GitObjectId.TryParse(result.StdoutText.Trim(), out GitObjectId id) ? id : null;
    }
}
