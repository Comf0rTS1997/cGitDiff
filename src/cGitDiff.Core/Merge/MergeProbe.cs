using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Merge;

/// <summary>Takes the before and after snapshots that tell a stopped operation from a finished or refused one.</summary>
public sealed class MergeProbe
{
    private const int MissingRevisionExitCode = 1;
    private const int DetachedHeadExitCode = 1;
    private const int HeadReadAttempts = 5;
    private const string HeadUnreadableText = "HEAD could not be read.";

    private static readonly TimeSpan HeadRetryDelay = TimeSpan.FromMilliseconds(100);

    private readonly IGitClientFactory clients;
    private readonly RepoStateReader states;

    public MergeProbe(IGitClientFactory clients, RepoStateReader states)
    {
        this.clients = clients;
        this.states = states;
    }

    public async Task<MergeSnapshot> CaptureAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Task<RepoState> state = states.ReadAsync(repo, cancellationToken);
        Task<GitObjectId> head = ReadHeadAsync(repo, cancellationToken);
        Task<bool> unmerged = HasUnmergedAsync(repo, cancellationToken);
        await Task.WhenAll(state, head, unmerged).ConfigureAwait(false);
        RepoState read = await state.ConfigureAwait(false);
        return new MergeSnapshot(read.Kind, read.Step, read.Total, await head.ConfigureAwait(false), await unmerged.ConfigureAwait(false));
    }

    public async Task<bool> HasUnmergedAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitResult result = await clients.For(repo).RunAsync(repo.ReadRequest("ls-files", "--unmerged", "-z"), cancellationToken).ConfigureAwait(false);
        return !result.Stdout.IsEmpty;
    }

    // A detached HEAD that does not resolve is a read that failed for a moment, not a repository without commits, so it is read again.
    private async Task<GitObjectId> ReadHeadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("rev-parse", "--verify", "--quiet", "HEAD") with { AcceptedExitCodes = [MissingRevisionExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);

        for (int attempt = 1; result.ExitCode != 0; attempt++)
        {
            if (await IsUnbornAsync(repo, cancellationToken).ConfigureAwait(false))
            {
                return GitObjectId.Empty;
            }

            if (attempt == HeadReadAttempts)
            {
                throw new GitError(request.Args, result.ExitCode, result.Stderr, HeadUnreadableText);
            }

            await Task.Delay(HeadRetryDelay, cancellationToken).ConfigureAwait(false);
            result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        }

        return GitObjectId.Parse(result.StdoutText.Trim());
    }

    private async Task<bool> IsUnbornAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("symbolic-ref", "--quiet", "HEAD") with { AcceptedExitCodes = [DetachedHeadExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0;
    }
}
