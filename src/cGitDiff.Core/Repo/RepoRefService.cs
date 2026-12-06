using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>Reads refs with a single for-each-ref and streams its records straight into the parser.</summary>
public sealed class RepoRefService : IRepoRefService
{
    private const string FormatPrefix = "--format=";

    private readonly IGitClientFactory clients;

    public RepoRefService(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<RepoRefs> GetRefsAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest(
            "for-each-ref",
            FormatPrefix + RepoRefParser.Format,
            "refs/heads",
            "refs/remotes",
            "refs/tags") with { Delimiter = GitDelimiter.LineFeed };

        Task<string?> configuredDefault = RepoDefaultBranchService.ReadAsync(clients, repo, cancellationToken);
        var parser = new RepoRefParser();

        await foreach (GitRecord record in clients.For(repo).StreamAsync(request, cancellationToken).ConfigureAwait(false))
        {
            parser.Add(record.Span);
        }

        RepoHeadInfo head = await RepoFiles.ReadHeadAsync(repo.GitDir, cancellationToken).ConfigureAwait(false);
        RepoRefs refs = parser.Build(head, await configuredDefault.ConfigureAwait(false));
        return RepoHeadResolver.IsStub(refs.Head) ? refs with { Head = await RepoHeadResolver.ResolveAsync(clients.For(repo), repo, cancellationToken).ConfigureAwait(false) } : refs;
    }
}
