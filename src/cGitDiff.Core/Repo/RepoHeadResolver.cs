using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>Reads HEAD through git for repositories whose HEAD file is only a stub, as in the reftable ref format.</summary>
internal static class RepoHeadResolver
{
    private const string LocalBranchPrefix = "refs/heads/";
    private const int NotSymbolicExitCode = 1;
    private const int UnbornExitCode = 1;
    private const int UnknownExitCode = 128;

    public static bool IsStub(RepoHeadInfo fileHead)
    {
        return fileHead.BranchName == RepoFiles.ReftableStubBranch;
    }

    public static async Task<RepoHeadInfo> ResolveAsync(IGitClient client, RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest symbolic = repo.ReadRequest("symbolic-ref", "-q", "HEAD") with { AcceptedExitCodes = [NotSymbolicExitCode] };
        GitRequest verify = repo.ReadRequest("rev-parse", "-q", "--verify", "HEAD") with { AcceptedExitCodes = [UnbornExitCode, UnknownExitCode] };
        GitResult branch = await client.RunAsync(symbolic, cancellationToken).ConfigureAwait(false);
        GitResult tip = await client.RunAsync(verify, cancellationToken).ConfigureAwait(false);
        GitObjectId id = tip.ExitCode == 0 && GitObjectId.TryParse(tip.StdoutText.Trim(), out GitObjectId parsed) ? parsed : GitObjectId.Empty;

        if (branch.ExitCode != 0)
        {
            return new RepoHeadInfo(null, id);
        }

        string name = branch.StdoutText.Trim();
        return new RepoHeadInfo(name.StartsWith(LocalBranchPrefix, StringComparison.Ordinal) ? name[LocalBranchPrefix.Length..] : name, id);
    }
}
