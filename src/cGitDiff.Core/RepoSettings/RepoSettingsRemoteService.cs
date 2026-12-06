using cGitDiff.Core.Git;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.RepoSettings;

/// <summary>Manages remotes with git remote and reads them from the config in one call.</summary>
public sealed class RepoSettingsRemoteService : IRepoSettingsRemoteService
{
    private const string RemoteLabel = "A remote name";
    private const string UrlLabel = "A remote URL";
    private const int NoMatchExitCode = 1;
    private const string TrackingSlash = "/";
    private const char LineFeed = '\n';
    private const char CarriageReturn = '\r';
    private const char ListingSeparator = '\t';

    private readonly IGitClientFactory clients;
    private readonly IRepoRefService refs;

    public RepoSettingsRemoteService(IGitClientFactory clients, IRepoRefService refs)
    {
        this.clients = clients;
        this.refs = refs;
    }

    public async Task<IReadOnlyList<RepoSettingsRemoteInfo>> ListAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Task<RepoRefs> refsTask = refs.GetRefsAsync(repo, cancellationToken);
        GitResult config = await ReadConfigAsync(repo, RepoSettingsRemoteConfigParser.RemoteListPattern, cancellationToken).ConfigureAwait(false);
        RepoRefs snapshot = await refsTask.ConfigureAwait(false);
        Dictionary<string, int> counts = snapshot.RemoteBranches
            .GroupBy(branch => branch.Remote, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        return RepoSettingsRemoteConfigParser.ParseRemotes(config.StdoutText, counts);
    }

    public async Task<IReadOnlyList<string>> GetTrackingBranchesAsync(RepoContext repo, string remote, CancellationToken cancellationToken)
    {
        string name = MergeArgument.Require(remote, RemoteLabel);
        GitResult config = await ReadConfigAsync(repo, RepoSettingsRemoteConfigParser.BranchRemotePattern, cancellationToken).ConfigureAwait(false);
        return RepoSettingsRemoteConfigParser.ParseBranchesOfRemote(config.StdoutText, name);
    }

    public Task AddAsync(RepoContext repo, string name, string url, CancellationToken cancellationToken)
    {
        return WriteAsync(repo, cancellationToken, "remote", "add", MergeArgument.Require(name, RemoteLabel), MergeArgument.Require(url, UrlLabel));
    }

    public Task SetUrlAsync(RepoContext repo, string name, string url, CancellationToken cancellationToken)
    {
        return WriteAsync(repo, cancellationToken, "remote", "set-url", MergeArgument.Require(name, RemoteLabel), MergeArgument.Require(url, UrlLabel));
    }

    public Task RenameAsync(RepoContext repo, string name, string newName, CancellationToken cancellationToken)
    {
        return WriteAsync(repo, cancellationToken, "remote", "rename", MergeArgument.Require(name, RemoteLabel), MergeArgument.Require(newName, RemoteLabel));
    }

    public async Task<IReadOnlyList<string>> PreviewPruneAsync(RepoContext repo, string name, CancellationToken cancellationToken)
    {
        string remote = MergeArgument.Require(name, RemoteLabel);
        IGitClient client = clients.For(repo);
        GitRequest specsRequest = repo.ReadRequest("config", "--get-all", $"remote.{remote}.fetch") with { AcceptedExitCodes = [NoMatchExitCode] };
        Task<GitResult> specs = client.RunAsync(specsRequest, cancellationToken);
        Task<GitResult> tracking = client.RunAsync(repo.ReadRequest("for-each-ref", "--format=%(refname)", RepoSettingsRemoteStaleBranches.TrackingPrefix + remote + TrackingSlash), cancellationToken);
        Task<GitResult> listed = client.RunAsync(repo.ReadRequest("ls-remote", "--refs", remote), cancellationToken);
        await Task.WhenAll(specs, tracking, listed).ConfigureAwait(false);
        GitResult specsResult = await specs.ConfigureAwait(false);
        GitResult trackingResult = await tracking.ConfigureAwait(false);
        GitResult listedResult = await listed.ConfigureAwait(false);

        HashSet<string> remoteRefs = [.. Lines(listedResult.StdoutText).Select(RefOfListing)];
        return RepoSettingsRemoteStaleBranches.Find(remote, Lines(specsResult.StdoutText), Lines(trackingResult.StdoutText), remoteRefs);
    }

    public Task PruneAsync(RepoContext repo, string name, CancellationToken cancellationToken)
    {
        return WriteAsync(repo, cancellationToken, "remote", "prune", MergeArgument.Require(name, RemoteLabel));
    }

    public Task RemoveAsync(RepoContext repo, string name, CancellationToken cancellationToken)
    {
        return WriteAsync(repo, cancellationToken, "remote", "remove", MergeArgument.Require(name, RemoteLabel));
    }

    private static List<string> Lines(string text)
    {
        return [.. text.Split(LineFeed).Select(line => line.TrimEnd(CarriageReturn)).Where(line => line.Length > 0)];
    }

    private static string RefOfListing(string line)
    {
        int tab = line.IndexOf(ListingSeparator);
        return tab < 0 ? line : line[(tab + 1)..];
    }

    private Task<GitResult> ReadConfigAsync(RepoContext repo, string pattern, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("config", "-z", "--get-regexp", pattern) with { AcceptedExitCodes = [NoMatchExitCode] };
        return clients.For(repo).RunAsync(request, cancellationToken);
    }

    private Task WriteAsync(RepoContext repo, CancellationToken cancellationToken, params string[] args)
    {
        return clients.For(repo).RunAsync(repo.WriteRequest(args), cancellationToken);
    }
}
