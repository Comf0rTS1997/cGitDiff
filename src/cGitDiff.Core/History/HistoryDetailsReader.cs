using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.History;

/// <summary>Loads the full message, signature, decorations and changed files of one commit.</summary>
public sealed class HistoryDetailsReader
{
    // The message comes last and may hold any text; every field before it is a single line.
    private const string DetailsFormat = "--format=" + HistoryLogFormat.HeaderFields
        + HistoryLogFormat.FieldSeparatorEscape + "%G?"
        + HistoryLogFormat.FieldSeparatorEscape + "%D"
        + HistoryLogFormat.FieldSeparatorEscape + "%B";

    private const string RefSeparator = ", ";
    private const string HeadPointer = "HEAD -> ";

    private readonly IGitClientFactory clients;
    private readonly IDiffService diffs;

    public HistoryDetailsReader(IGitClientFactory clients, IDiffService diffs)
    {
        this.clients = clients;
        this.diffs = diffs;
    }

    public async Task<HistoryCommitDetails> ReadAsync(RepoContext repo, GitObjectId id, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("log", "--no-color", "--no-show-signature", "--decorate=short", "--max-count=1", DetailsFormat, id.ToString(), "--");
        Task<GitResult> logTask = clients.For(repo).RunAsync(request, cancellationToken);
        Task<IReadOnlyList<DiffFileChange>> filesTask = diffs.GetChangesAsync(repo, new DiffTarget.CommitVsFirstParent(id), cancellationToken);

        await Task.WhenAll(logTask, filesTask).ConfigureAwait(false);
        GitResult log = await logTask.ConfigureAwait(false);
        IReadOnlyList<DiffFileChange> files = await filesTask.ConfigureAwait(false);
        return Parse(log.Stdout.Span, files);
    }

    private static HistoryCommitDetails Parse(ReadOnlySpan<byte> stdout, IReadOnlyList<DiffFileChange> files)
    {
        ReadOnlySpan<byte> rest = stdout;
        var parser = new HistoryLogParser(new HistoryTextInterner());
        HistoryCommitHeader header = parser.TryParseHeader(ref rest) ?? throw new InvalidDataException("git log returned a commit the history parser cannot read.");
        HistoryCommitSignature signature = ParseSignature(HistoryLogParser.NextField(ref rest, HistoryLogFormat.FieldSeparator));
        IReadOnlyList<string> refs = ParseRefs(HistoryLogParser.NextField(ref rest, HistoryLogFormat.FieldSeparator));
        string message = GitRecord.Decode(rest).TrimEnd('\n', '\r');
        return new HistoryCommitDetails(header, message, signature, refs, files);
    }

    private static HistoryCommitSignature ParseSignature(ReadOnlySpan<byte> field)
    {
        if (field.IsEmpty)
        {
            return HistoryCommitSignature.None;
        }

        return (char)field[0] switch
        {
            'G' => HistoryCommitSignature.Good,
            'B' => HistoryCommitSignature.Bad,
            'U' => HistoryCommitSignature.GoodUnknownValidity,
            'X' => HistoryCommitSignature.GoodExpired,
            'Y' => HistoryCommitSignature.GoodExpiredKey,
            'R' => HistoryCommitSignature.GoodRevokedKey,
            'E' => HistoryCommitSignature.CannotCheck,
            _ => HistoryCommitSignature.None,
        };
    }

    private static IReadOnlyList<string> ParseRefs(ReadOnlySpan<byte> field)
    {
        if (field.IsEmpty)
        {
            return [];
        }

        var refs = new List<string>();

        foreach (string part in GitRecord.Decode(field).Split(RefSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            AddRef(refs, part);
        }

        return refs;
    }

    private static void AddRef(List<string> refs, string decoration)
    {
        if (!decoration.StartsWith(HeadPointer, StringComparison.Ordinal))
        {
            refs.Add(decoration);
            return;
        }

        refs.Add(decoration[HeadPointer.Length..]);
        refs.Add("HEAD");
    }
}
