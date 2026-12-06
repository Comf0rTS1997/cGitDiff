using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.History;

/// <summary>Reads remote names and urls with two git calls and parses the url of the chosen remote.</summary>
public sealed class HistoryRemoteLinkService : IHistoryRemoteLinkService
{
    private const string DefaultRemote = "origin";

    private readonly IGitClientFactory clients;

    public HistoryRemoteLinkService(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<HistoryRemoteLink?> GetLinkAsync(RepoContext repo, string? preferredRemote, CancellationToken cancellationToken)
    {
        IGitClient client = clients.For(repo);
        GitResult names = await client.RunAsync(repo.ReadRequest("remote"), cancellationToken).ConfigureAwait(false);
        string[] remotes = names.StdoutText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? chosen = Choose(remotes, preferredRemote);

        if (chosen is null)
        {
            return null;
        }

        GitResult url = await client.RunAsync(repo.ReadRequest("remote", "get-url", chosen), cancellationToken).ConfigureAwait(false);
        return HistoryRemoteLinkParser.TryParse(url.StdoutText);
    }

    private static string? Choose(string[] remotes, string? preferred)
    {
        if (preferred is not null && remotes.Contains(preferred))
        {
            return preferred;
        }

        return remotes.Contains(DefaultRemote) ? DefaultRemote : remotes.FirstOrDefault();
    }
}
