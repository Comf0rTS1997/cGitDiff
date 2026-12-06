using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Branch;

/// <summary>Creates, switches, renames, deletes and re-tracks branches with plain git branch and switch calls.</summary>
public sealed class BranchService : IBranchService
{
    private const string BranchName = "A branch name";
    private const string RevisionName = "A revision";
    private const string RemoteName = "A remote name";
    private const int NotAncestorExitCode = 1;

    private readonly IGitClientFactory clients;

    public BranchService(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public Task CreateAsync(RepoContext repo, string name, string startPoint, BranchTrackMode trackMode, bool checkout, CancellationToken cancellationToken)
    {
        string tracking = trackMode == BranchTrackMode.Track ? "--track" : "--no-track";
        string branch = MergeArgument.Require(name, BranchName);
        string start = MergeArgument.Require(startPoint, RevisionName);
        return checkout
            ? WriteAsync(repo, cancellationToken, "switch", "--create", branch, tracking, start)
            : WriteAsync(repo, cancellationToken, "branch", tracking, branch, start);
    }

    public Task CheckoutAsync(RepoContext repo, string name, CancellationToken cancellationToken)
    {
        return WriteAsync(repo, cancellationToken, "switch", MergeArgument.Require(name, BranchName));
    }

    public Task CheckoutDetachedAsync(RepoContext repo, string rev, CancellationToken cancellationToken)
    {
        return WriteAsync(repo, cancellationToken, "switch", "--detach", MergeArgument.Require(rev, RevisionName));
    }

    public Task CheckoutAndTrackAsync(RepoContext repo, string remoteBranch, string localName, CancellationToken cancellationToken)
    {
        string local = MergeArgument.Require(localName, BranchName);
        string remote = MergeArgument.Require(remoteBranch, BranchName);
        return WriteAsync(repo, cancellationToken, "switch", "--create", local, "--track", remote);
    }

    public Task RenameAsync(RepoContext repo, string oldName, string newName, CancellationToken cancellationToken)
    {
        string from = MergeArgument.Require(oldName, BranchName);
        string to = MergeArgument.Require(newName, BranchName);
        return WriteAsync(repo, cancellationToken, "branch", "--move", from, to);
    }

    public Task DeleteAsync(RepoContext repo, string name, bool force, CancellationToken cancellationToken)
    {
        return WriteAsync(repo, cancellationToken, "branch", force ? "-D" : "-d", MergeArgument.Require(name, BranchName));
    }

    public Task DeleteRemoteAsync(RepoContext repo, string remote, string branch, CancellationToken cancellationToken)
    {
        string remoteName = MergeArgument.Require(remote, RemoteName);
        string branchName = MergeArgument.Require(branch, BranchName);
        return WriteAsync(repo, cancellationToken, "push", remoteName, "--delete", branchName);
    }

    public Task SetUpstreamAsync(RepoContext repo, string branch, string upstream, CancellationToken cancellationToken)
    {
        string target = "--set-upstream-to=" + MergeArgument.Require(upstream, BranchName);
        return WriteAsync(repo, cancellationToken, "branch", target, MergeArgument.Require(branch, BranchName));
    }

    public Task UnsetUpstreamAsync(RepoContext repo, string branch, CancellationToken cancellationToken)
    {
        return WriteAsync(repo, cancellationToken, "branch", "--unset-upstream", MergeArgument.Require(branch, BranchName));
    }

    public async Task<bool> IsMergedAsync(RepoContext repo, string branch, string into, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest(
            "merge-base",
            "--is-ancestor",
            MergeArgument.Require(branch, BranchName),
            MergeArgument.Require(into, BranchName)) with { AcceptedExitCodes = [NotAncestorExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    private async Task WriteAsync(RepoContext repo, CancellationToken cancellationToken, params string[] args)
    {
        await clients.For(repo).RunAsync(repo.WriteRequest(args), cancellationToken).ConfigureAwait(false);
    }
}
