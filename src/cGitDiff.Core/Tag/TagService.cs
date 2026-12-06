using System.Text;
using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Tag;

/// <summary>Creates, deletes and pushes tags with plain git tag and push calls.</summary>
public sealed class TagService : ITagService
{
    private const string TagName = "A tag name";
    private const string RevisionName = "A revision";
    private const string RemoteName = "A remote name";
    private const string StdinMarker = "-";
    private const int ListingFieldCount = 2;

    private static readonly TimeSpan LandedCheckTimeout = TimeSpan.FromSeconds(10);

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly IGitClientFactory clients;

    public TagService(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public Task CreateLightweightAsync(RepoContext repo, string name, string target, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest("tag", MergeArgument.Require(name, TagName), MergeArgument.Require(target, RevisionName));
        return RunAsync(repo, request, cancellationToken);
    }

    public Task CreateAnnotatedAsync(RepoContext repo, string name, string target, string message, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            throw new GitError([], GitError.NotStartedExitCode, string.Empty, "An annotated tag needs a message.");
        }

        GitRequest request = repo.WriteRequest(
            "tag",
            "--annotate",
            "--cleanup=whitespace",
            "--file",
            StdinMarker,
            MergeArgument.Require(name, TagName),
            MergeArgument.Require(target, RevisionName)) with { Stdin = Utf8.GetBytes(message) };
        return RunAsync(repo, request, cancellationToken);
    }

    public Task DeleteAsync(RepoContext repo, string name, CancellationToken cancellationToken)
    {
        return RunAsync(repo, repo.WriteRequest("tag", "--delete", MergeArgument.Require(name, TagName)), cancellationToken);
    }

    public async Task PushAsync(RepoContext repo, string remote, string name, IProgress<GitProgress>? progress, CancellationToken cancellationToken)
    {
        string remoteName = MergeArgument.Require(remote, RemoteName);
        string tagRef = TagRef(name);
        GitRequest request = repo.WriteRequest("push", "--progress", remoteName, tagRef) with { Progress = progress, CancelKillsWrite = true };

        try
        {
            await RunAsync(repo, request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // A cancel that lands after git finished must not report a tag that reached the remote as cancelled.
            if (await HasLandedAsync(repo, remoteName, tagRef).ConfigureAwait(false))
            {
                return;
            }

            throw;
        }
    }

    public Task DeleteRemoteAsync(RepoContext repo, string remote, string name, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest("push", MergeArgument.Require(remote, RemoteName), "--delete", TagRef(name));
        return RunAsync(repo, request, cancellationToken);
    }

    private static string TagRef(string name)
    {
        return RepoRefNames.TagPrefix + MergeArgument.Require(name, TagName);
    }

    private async Task RunAsync(RepoContext repo, GitRequest request, CancellationToken cancellationToken)
    {
        await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> HasLandedAsync(RepoContext repo, string remote, string tagRef)
    {
        using var timeout = new CancellationTokenSource(LandedCheckTimeout);

        try
        {
            GitRequest local = repo.ReadRequest("rev-parse", "--verify", "--quiet", tagRef);
            GitRequest listing = repo.ReadRequest("ls-remote", remote, tagRef) with { NonInteractive = true };
            string localId = (await clients.For(repo).RunAsync(local, timeout.Token).ConfigureAwait(false)).StdoutText.Trim();
            string remoteListing = (await clients.For(repo).RunAsync(listing, timeout.Token).ConfigureAwait(false)).StdoutText;
            return remoteListing.Split('\n', StringSplitOptions.RemoveEmptyEntries).Any(line => IsListingOf(line, localId, tagRef));
        }
        catch (Exception error) when (error is GitError or OperationCanceledException)
        {
            // When the remote cannot be asked quickly the cancel stays a cancel.
            return false;
        }
    }

    private static bool IsListingOf(string line, string objectId, string tagRef)
    {
        string[] parts = line.Trim().Split('\t');
        return parts.Length == ListingFieldCount && parts[0] == objectId && parts[1] == tagRef;
    }
}
