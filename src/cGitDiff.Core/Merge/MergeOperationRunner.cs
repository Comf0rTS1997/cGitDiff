using System.Text.RegularExpressions;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Merge;

/// <summary>Runs one write that may stop for the user and reports Completed, Stopped or NothingToDo; a refusal still throws.</summary>
public sealed partial class MergeOperationRunner
{
    private readonly IGitClientFactory clients;
    private readonly MergeProbe probe;

    public MergeOperationRunner(IGitClientFactory clients, MergeProbe probe)
    {
        this.clients = clients;
        this.probe = probe;
    }

    public async Task<MergeOperationOutcome> RunAsync(RepoContext repo, GitRequest request, CancellationToken cancellationToken)
    {
        MergeSnapshot before = await probe.CaptureAsync(repo, cancellationToken).ConfigureAwait(false);
        GitResult result;

        try
        {
            result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (GitError)
        {
            MergeSnapshot failed = await probe.CaptureAsync(repo, CancellationToken.None).ConfigureAwait(false);

            if (failed.StoppedSince(before))
            {
                return MergeOperationOutcome.Stopped;
            }

            throw;
        }

        // Git has finished here, so a cancel that came in meanwhile must not hide what it did.
        MergeSnapshot after = await probe.CaptureAsync(repo, CancellationToken.None).ConfigureAwait(false);

        if (after.StoppedSince(before))
        {
            return MergeOperationOutcome.Stopped;
        }

        bool upToDate = after.Head == before.Head && (UpToDateText().IsMatch(result.StdoutText) || UpToDateText().IsMatch(result.Stderr));
        return upToDate ? MergeOperationOutcome.NothingToDo : MergeOperationOutcome.Completed;
    }

    [GeneratedRegex(@"Already up to date|Current branch \S+ is up to date", RegexOptions.CultureInvariant)]
    private static partial Regex UpToDateText();
}
