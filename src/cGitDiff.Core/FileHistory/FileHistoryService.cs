using System.Runtime.CompilerServices;
using cGitDiff.Core.Blame;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.FileHistory;

/// <summary>Streams one `git log --follow --name-status` so each commit arrives with the path the file had in it.</summary>
public sealed class FileHistoryService : IFileHistoryService
{
    private const string FormatArgument = "--format=%x1e" + HistoryLogFormat.HeaderFields;

    private readonly IGitClientFactory clients;
    private readonly IHistoryLogService logs;

    public FileHistoryService(IGitClientFactory clients, IHistoryLogService logs)
    {
        this.clients = clients;
        this.logs = logs;
    }

    public async IAsyncEnumerable<FileHistoryBatch> StreamAsync(RepoContext repo, string path, string? revision, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string start = await ResolveStartAsync(repo, revision, cancellationToken).ConfigureAwait(false);
        // Literal pathspecs keep a file name such as a[1].txt from being read as a glob that also matches a1.txt.
        GitRequest request = repo.ReadRequest("--literal-pathspecs", "-c", "core.quotePath=false", "log", "--no-color", "--no-show-signature", "--decorate=no", "-z", "--follow", "--name-status", FormatArgument, start, "--", path)
            with { Delimiter = GitDelimiter.Nul };

        var parser = new FileHistoryParser(new HistoryLogParser(new HistoryTextInterner()), path);
        var pending = new List<FileHistoryEntry>(FileHistoryBatch.BatchSize);

        await foreach (GitRecord record in clients.For(repo).StreamAsync(request, cancellationToken).ConfigureAwait(false))
        {
            if (parser.Push(record.Span) is not { } entry)
            {
                continue;
            }

            pending.Add(entry);

            if (pending.Count == FileHistoryBatch.BatchSize)
            {
                yield return new FileHistoryBatch(pending.ToArray(), false);
                pending.Clear();
            }
        }

        if (parser.Finish() is { } last)
        {
            pending.Add(last);
        }

        yield return new FileHistoryBatch(pending.ToArray(), true);
    }

    private async Task<string> ResolveStartAsync(RepoContext repo, string? revision, CancellationToken cancellationToken)
    {
        if (revision is null)
        {
            return "HEAD";
        }

        GitObjectId? id = await logs.ResolveAsync(repo, revision, cancellationToken).ConfigureAwait(false);
        return (id ?? throw new BlameRevisionNotFoundException(revision)).ToString();
    }
}
