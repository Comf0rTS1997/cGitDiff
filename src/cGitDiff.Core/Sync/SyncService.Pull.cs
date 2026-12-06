using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Sync;

public sealed partial class SyncService
{
    private const string FetchHeadRef = "FETCH_HEAD";
    private const string AutostashSwitch = "--autostash";
    private const string RebaseMergesSwitch = "--rebase-merges";
    private const string UpstreamRef = "@{upstream}";
    private const int NoUpstreamExitCode = 128;

    /// <summary>Fetches, then merges or rebases: only the fetch can be cancelled, and the merge always runs to its end.</summary>
    public async Task<MergeOperationOutcome> PullAsync(RepoContext repo, SyncPullRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken)
    {
        request.Phases?.Report(SyncPullPhase.Fetching);
        await FetchForPullAsync(repo, request, progress, cancellationToken).ConfigureAwait(false);

        request.Phases?.Report(SyncPullPhase.Integrating);
        SyncPullConfig config = await SyncPullConfig.ReadAsync(clients.For(repo), repo, CancellationToken.None).ConfigureAwait(false);
        return await runner.RunAsync(repo, IntegrationRequest(repo, request.Mode, config), CancellationToken.None).ConfigureAwait(false);
    }

    private async Task FetchForPullAsync(RepoContext repo, SyncPullRequest request, IProgress<GitProgress>? progress, CancellationToken cancellationToken)
    {
        GitObjectId upstreamBefore = await ReadUpstreamAsync(repo).ConfigureAwait(false);
        var args = new List<string> { "fetch", "--progress" };

        if (request.Prune)
        {
            args.Add("--prune");
        }

        GitRequest git = repo.WriteRequest([.. args]) with { Progress = progress, CancelKillsWrite = true };

        try
        {
            await clients.For(repo).RunAsync(git, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw await CancelledAsync(repo, upstreamBefore).ConfigureAwait(false);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            throw await CancelledAsync(repo, upstreamBefore).ConfigureAwait(false);
        }
    }

    private async Task<SyncPullCancelledException> CancelledAsync(RepoContext repo, GitObjectId upstreamBefore)
    {
        GitObjectId upstreamAfter = await ReadUpstreamAsync(repo).ConfigureAwait(false);
        return new SyncPullCancelledException(upstreamAfter != upstreamBefore);
    }

    // The pull.* config keeps applying, except where the mode the user picked already says how to integrate.
    private static GitRequest IntegrationRequest(RepoContext repo, SyncPullMode mode, SyncPullConfig config)
    {
        var args = new List<string>();

        switch (mode)
        {
            case SyncPullMode.Merge:
                args.AddRange(["merge", "--no-edit"]);

                if (config.FastForwardSwitch is { } fastForward)
                {
                    args.Add(fastForward);
                }

                break;
            case SyncPullMode.FfOnly:
                args.AddRange(["merge", "--no-edit", "--ff-only"]);
                break;
            case SyncPullMode.Rebase:
                args.Add("rebase");

                if (config.RebaseMerges)
                {
                    args.Add(RebaseMergesSwitch);
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }

        if (config.Autostash)
        {
            args.Add(AutostashSwitch);
        }

        if (mode != SyncPullMode.Rebase)
        {
            args.Add(FetchHeadRef);
        }

        return repo.WriteRequest([.. args]) with { Environment = MergeEnvironment.NoEditor };
    }

    private async Task<GitObjectId> ReadUpstreamAsync(RepoContext repo)
    {
        GitRequest request = repo.ReadRequest("rev-parse", "--verify", "--quiet", UpstreamRef) with { AcceptedExitCodes = [MissingRefExitCode, NoUpstreamExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, CancellationToken.None).ConfigureAwait(false);
        return result.ExitCode == 0 ? GitObjectId.Parse(result.StdoutText.Trim()) : GitObjectId.Empty;
    }
}
