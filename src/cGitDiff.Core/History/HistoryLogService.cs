using System.Runtime.CompilerServices;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.History;

/// <summary>Reads history through one streaming git log, so the first page shows while git is still running.</summary>
public sealed class HistoryLogService : IHistoryLogService
{
    private const int ParentOnlyCount = 1;
    private const int NotFoundExitCode = 1;
    private const string CommitPeel = "^{commit}";

    private readonly IGitClientFactory clients;
    private readonly HistoryDetailsReader detailsReader;
    private readonly HistoryReflogReader reflogReader;

    public HistoryLogService(IGitClientFactory clients, HistoryDetailsReader detailsReader, HistoryReflogReader reflogReader)
    {
        this.clients = clients;
        this.detailsReader = detailsReader;
        this.reflogReader = reflogReader;
    }

    public async IAsyncEnumerable<HistoryCommitBatch> StreamAsync(RepoContext repo, HistoryLogQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        IReadOnlyList<GitObjectId> worktreeHeads = query.Scope == HistoryLogScope.AllRefs
            ? await HistoryWorktreeHeads.ReadDetachedAsync(repo, cancellationToken).ConfigureAwait(false)
            : [];

        GitRequest request = repo.ReadRequest([.. HistoryLogArguments.Build(query, worktreeHeads)]) with { Delimiter = GitDelimiter.Nul };
        var parser = new HistoryLogParser(new HistoryTextInterner());
        var pending = new List<HistoryCommitHeader>(HistoryCommitBatch.BatchSize);

        await foreach (GitRecord record in clients.For(repo).StreamAsync(request, cancellationToken).ConfigureAwait(false))
        {
            HistoryCommitHeader? header = parser.TryParse(record.Span);

            if (header is null)
            {
                continue;
            }

            pending.Add(header);

            if (pending.Count == HistoryCommitBatch.BatchSize)
            {
                yield return new HistoryCommitBatch(pending.ToArray(), false);
                pending.Clear();
            }
        }

        yield return new HistoryCommitBatch(pending.ToArray(), true);
    }

    public Task<HistoryCommitDetails> GetDetailsAsync(RepoContext repo, GitObjectId id, CancellationToken cancellationToken)
    {
        return detailsReader.ReadAsync(repo, id, cancellationToken);
    }

    public async Task<HistoryCommitHeader?> GetHeaderAsync(RepoContext repo, string rev, CancellationToken cancellationToken)
    {
        GitObjectId? id = await ResolveAsync(repo, rev, cancellationToken).ConfigureAwait(false);

        if (id is null)
        {
            return null;
        }

        GitRequest request = repo.ReadRequest("log", "--no-color", "--no-show-signature", "--decorate=no", "-z", "--max-count=" + ParentOnlyCount, HistoryLogFormat.FormatArgument, id.Value.ToString(), "--");
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        var parser = new HistoryLogParser(new HistoryTextInterner());
        return parser.TryParse(result.Stdout.Span.TrimEnd((byte)0));
    }

    public Task<IReadOnlyList<HistoryReflogEntry>> GetReflogAsync(RepoContext repo, string refName, int skip, int maxCount, CancellationToken cancellationToken)
    {
        return reflogReader.ReadAsync(repo, refName, skip, maxCount, cancellationToken);
    }

    public async Task<GitObjectId?> ResolveAsync(RepoContext repo, string rev, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("rev-parse", "--verify", "--quiet", "--end-of-options", rev + CommitPeel)
            with { AcceptedExitCodes = [NotFoundExitCode] };

        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 && GitObjectId.TryParse(result.StdoutText.Trim(), out GitObjectId id) ? id : null;
    }

    public async Task<bool> IsAncestorAsync(RepoContext repo, GitObjectId ancestor, GitObjectId descendant, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("merge-base", "--is-ancestor", ancestor.ToString(), descendant.ToString())
            with { AcceptedExitCodes = [NotFoundExitCode] };

        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0;
    }
}
