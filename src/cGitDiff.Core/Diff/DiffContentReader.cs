using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Diff;

/// <summary>Reads one side of a diff target by working out the revision of that side, including the merge base of a three-dot range.</summary>
public sealed class DiffContentReader : IDiffContentReader
{
    private readonly DiffBlobReader blobs;
    private readonly IGitClientFactory clients;

    public DiffContentReader(DiffBlobReader blobs, IGitClientFactory clients)
    {
        this.blobs = blobs;
        this.clients = clients;
    }

    public async Task<byte[]> ReadSideAsync(RepoContext repo, DiffTarget target, DiffSide side, string path, CancellationToken cancellationToken)
    {
        DiffTarget sides = await DiffStashTargets.ForPathAsync(clients, repo, target, path, cancellationToken).ConfigureAwait(false);
        string rev = await ResolveRevisionAsync(repo, sides, side, cancellationToken).ConfigureAwait(false);
        return await blobs.ReadAsync(repo, rev, path, cancellationToken).ConfigureAwait(false);
    }

    public async Task<GitObjectId?> ResolveNewSideCommitAsync(RepoContext repo, DiffTarget target, CancellationToken cancellationToken)
    {
        string? rev = DiffTargetRevisions.SideRevision(target, DiffSide.New);

        if (rev is null || rev == DiffRevisions.WorkingTree || rev == DiffRevisions.Index)
        {
            return null;
        }

        GitRequest request = repo.ReadRequest("rev-parse", "--verify", "--quiet", rev + "^{commit}") with { AcceptedExitCodes = [1] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return GitObjectId.TryParse(result.StdoutText.Trim(), out GitObjectId id) ? id : null;
    }

    internal async Task<string> ResolveRevisionAsync(RepoContext repo, DiffTarget target, DiffSide side, CancellationToken cancellationToken)
    {
        string? rev = DiffTargetRevisions.SideRevision(target, side);

        if (rev is not null)
        {
            return rev;
        }

        var range = (DiffTarget.CommitRange)target;
        GitResult result = await clients.For(repo).RunAsync(repo.ReadRequest("merge-base", range.From, range.To), cancellationToken).ConfigureAwait(false);
        return result.StdoutText.Trim();
    }
}
