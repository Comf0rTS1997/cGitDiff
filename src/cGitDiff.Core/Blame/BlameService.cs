using System.Runtime.CompilerServices;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Blame;

/// <summary>Runs one streaming `git blame --incremental` per request and parses it as it arrives.</summary>
public sealed class BlameService : IBlameService
{
    private const string WorkingTreeEncodingAttribute = "working-tree-encoding";
    private const string UnsetAttribute = "unset";
    private const string UnspecifiedAttribute = "unspecified";
    private const int AttributeValueField = 2;
    private const char NulSeparator = '\0';

    private readonly IGitClientFactory clients;
    private readonly IHistoryLogService logs;
    private readonly IDiffService diffs;

    public BlameService(IGitClientFactory clients, IHistoryLogService logs, IDiffService diffs)
    {
        this.clients = clients;
        this.logs = logs;
        this.diffs = diffs;
    }

    public async IAsyncEnumerable<BlameBatch> StreamAsync(RepoContext repo, BlameRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        GitObjectId? revision = request.Revision is null ? null : await ResolveAsync(repo, request.Revision, cancellationToken).ConfigureAwait(false);
        GitRequest git = repo.ReadRequest([.. BlameArguments.Build(repo, request, revision)]) with { Delimiter = GitDelimiter.LineFeed };
        var parser = new BlameIncrementalParser();
        var pending = new List<BlameChunk>(BlameBatch.BatchSize);

        await foreach (GitRecord record in clients.For(repo).StreamAsync(git, cancellationToken).ConfigureAwait(false))
        {
            if (parser.PushLine(record.Span) is not { } chunk)
            {
                continue;
            }

            pending.Add(chunk);

            if (pending.Count == BlameBatch.BatchSize)
            {
                yield return new BlameBatch(pending.ToArray(), false);
                pending.Clear();
            }
        }

        yield return new BlameBatch(pending.ToArray(), true);
    }

    public async Task<BlameText> ReadTextAsync(RepoContext repo, string? revision, string path, CancellationToken cancellationToken)
    {
        string rev = DiffRevisions.WorkingTree;

        if (revision is not null)
        {
            rev = (await ResolveAsync(repo, revision, cancellationToken).ConfigureAwait(false)).ToString();
        }

        byte[] bytes = await diffs.GetBlobAsync(repo, rev, path, cancellationToken).ConfigureAwait(false);

        if (BlameText.TryDecode(bytes) is { } plain)
        {
            return plain;
        }

        string? encoding = await ReadWorkingTreeEncodingAsync(repo, path, cancellationToken).ConfigureAwait(false);
        return BlameText.FromBytes(bytes, encoding);
    }

    public async Task<IReadOnlyList<string>> ListFilesAsync(RepoContext repo, string? revision, CancellationToken cancellationToken)
    {
        GitRequest request = revision is null
            ? repo.ReadRequest("ls-files", "-z", "--cached")
            : repo.ReadRequest("ls-tree", "-r", "--name-only", "-z", (await ResolveAsync(repo, revision, cancellationToken).ConfigureAwait(false)).ToString());
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.StdoutText.Split(NulSeparator, StringSplitOptions.RemoveEmptyEntries);
    }

    // Only a file that is not plain text pays for the extra git call.
    private async Task<string?> ReadWorkingTreeEncodingAsync(RepoContext repo, string path, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("check-attr", "-z", WorkingTreeEncodingAttribute, "--", path);
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        string[] fields = result.StdoutText.Split('\0');
        string? value = fields.Length > AttributeValueField ? fields[AttributeValueField] : null;
        return value is UnsetAttribute or UnspecifiedAttribute ? null : value;
    }

    private async Task<GitObjectId> ResolveAsync(RepoContext repo, string revision, CancellationToken cancellationToken)
    {
        GitObjectId? id = await logs.ResolveAsync(repo, revision, cancellationToken).ConfigureAwait(false);
        return id ?? throw new BlameRevisionNotFoundException(revision);
    }
}
