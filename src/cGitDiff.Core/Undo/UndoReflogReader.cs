using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Undo;

/// <summary>Reads the newest lines of a ref's reflog through `git log --walk-reflogs`.</summary>
internal sealed class UndoReflogReader
{
    private const char FieldSeparator = '\0';
    private const string Format = "--format=%H%x00%gs";

    private readonly IGitClientFactory clients;

    public UndoReflogReader(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<IReadOnlyList<UndoReflogEntry>> ReadAsync(RepoContext repo, string refName, int count, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("log", "--walk-reflogs", Format, $"--max-count={count}", refName);
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.StdoutText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(ParseLine)
            .ToArray();
    }

    private static UndoReflogEntry ParseLine(string line)
    {
        int split = line.IndexOf(FieldSeparator);

        if (split < 0)
        {
            throw new InvalidDataException($"A reflog line has no subject: '{line}'.");
        }

        return new UndoReflogEntry(GitObjectId.Parse(line.AsSpan(0, split)), line[(split + 1)..].Trim());
    }
}
