using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Diff;

/// <summary>Reads change lists, file diffs and file contents through git, one process per call and never one per file of a list.</summary>
public sealed partial class DiffService : IDiffService
{
    private const int GitBadRevisionExitCode = 128;

    private readonly IGitClientFactory clients;
    private readonly DiffBlobReader blobs;
    private readonly DiffContentReader contents;

    public DiffService(IGitClientFactory clients, DiffBlobReader blobs, DiffContentReader contents)
    {
        this.clients = clients;
        this.blobs = blobs;
        this.contents = contents;
    }

    public Task<byte[]> GetBlobAsync(RepoContext repo, string rev, string path, CancellationToken cancellationToken)
    {
        return blobs.ReadAsync(repo, rev, path, cancellationToken);
    }

    public async Task<IReadOnlyList<DiffFileChange>> GetChangesAsync(RepoContext repo, DiffTarget target, CancellationToken cancellationToken)
    {
        GitResult result = await RunTargetAsync(repo, target, DiffArguments.ForChangeList, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<DiffChangeEntry> entries = DiffChangeListParser.Parse(result.Stdout.Span);
        return await AttachBinarySizesAsync(repo, target, entries, cancellationToken).ConfigureAwait(false);
    }

    // A root commit has no first parent, so it is retried against the empty tree.
    private async Task<GitResult> RunTargetAsync(RepoContext repo, DiffTarget target, Func<IReadOnlyList<string>, string[]> buildArguments, CancellationToken cancellationToken)
    {
        try
        {
            return await RunDiffAsync(repo, buildArguments(DiffTargetRevisions.ToArguments(target, false)), target, cancellationToken).ConfigureAwait(false);
        }
        catch (GitError error) when (DiffTargetRevisions.MayBeRootCommit(target) && error.ExitCode == GitBadRevisionExitCode)
        {
            return await RunDiffAsync(repo, buildArguments(DiffTargetRevisions.ToArguments(target, true)), target, cancellationToken).ConfigureAwait(false);
        }
    }

    // A diff against the working tree refreshes the index, so it queues behind writes and cannot collide with a stage or commit.
    private Task<GitResult> RunDiffAsync(RepoContext repo, string[] args, DiffTarget target, CancellationToken cancellationToken)
    {
        GitAccess access = DiffTargetRevisions.NewSideIsWorkingTree(target) ? GitAccess.ReadRefreshingIndex : GitAccess.Read;
        return clients.For(repo).RunAsync(repo.ReadRequest(args) with { Access = access }, cancellationToken);
    }
}
