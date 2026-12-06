using System.Globalization;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.History;

/// <summary>Reads one page of a reflog in time order; the old id of an entry is the new id of the entry before it.</summary>
public sealed class HistoryReflogReader
{
    private const int MissingReflogExitCode = 1;
    private const int FieldCount = 3;
    private const char FieldSeparator = (char)HistoryLogFormat.FieldSeparator;
    private const char RecordSeparator = '\0';
    private const string SelectorOpen = "@{";
    private const char SelectorClose = '}';
    private const string Format = "--format=%H" + HistoryLogFormat.FieldSeparatorEscape + "%gD" + HistoryLogFormat.FieldSeparatorEscape + "%gs";

    private readonly IGitClientFactory clients;

    public HistoryReflogReader(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<IReadOnlyList<HistoryReflogEntry>> ReadAsync(RepoContext repo, string refName, int skip, int maxCount, CancellationToken cancellationToken)
    {
        IGitClient client = clients.For(repo);

        if (!await HasReflogAsync(client, repo, refName, cancellationToken).ConfigureAwait(false))
        {
            return [];
        }

        GitRequest request = repo.ReadRequest(
            "reflog",
            "show",
            "--no-color",
            "--no-show-signature",
            "-z",
            "--date=unix",
            Format,
            "--skip=" + skip.ToString(CultureInfo.InvariantCulture),
            "--max-count=" + (maxCount + 1).ToString(CultureInfo.InvariantCulture),
            refName,
            "--");

        GitResult result = await client.RunAsync(request, cancellationToken).ConfigureAwait(false);
        return ParseEntries(result.StdoutText, skip, maxCount);
    }

    private static async Task<bool> HasReflogAsync(IGitClient client, RepoContext repo, string refName, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("reflog", "exists", refName) with { AcceptedExitCodes = [MissingReflogExitCode] };
        GitResult result = await client.RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    private static List<HistoryReflogEntry> ParseEntries(string stdout, int skip, int maxCount)
    {
        List<string[]> records = SplitRecords(stdout);
        var entries = new List<HistoryReflogEntry>(Math.Min(records.Count, maxCount));

        for (int i = 0; i < records.Count && i < maxCount; i++)
        {
            string[] fields = records[i];
            GitObjectId newId = GitObjectId.Parse(fields[0]);
            GitObjectId oldId = i + 1 < records.Count ? GitObjectId.Parse(records[i + 1][0]) : GitObjectId.FromBytes(new byte[newId.ByteLength]);
            entries.Add(new HistoryReflogEntry(skip + i, newId, oldId, fields[2], ParseTime(fields[1])));
        }

        return entries;
    }

    // Records split first, fields second and only the values are trimmed, so an empty message keeps its field.
    private static List<string[]> SplitRecords(string stdout)
    {
        var records = new List<string[]>();

        foreach (string record in stdout.Split(RecordSeparator))
        {
            if (record.Trim().Length == 0)
            {
                continue;
            }

            string[] fields = record.Split(FieldSeparator, FieldCount);

            if (fields.Length < FieldCount)
            {
                throw new InvalidDataException($"git reflog returned a record with {fields.Length} of {FieldCount} fields: '{record.Trim()}'.");
            }

            records.Add(Array.ConvertAll(fields, field => field.Trim()));
        }

        return records;
    }

    private static DateTimeOffset ParseTime(string selector)
    {
        int open = selector.LastIndexOf(SelectorOpen, StringComparison.Ordinal);
        int close = selector.LastIndexOf(SelectorClose);

        if (open < 0 || close < open || !long.TryParse(selector.AsSpan(open + SelectorOpen.Length, close - open - SelectorOpen.Length), CultureInfo.InvariantCulture, out long unix))
        {
            throw new InvalidDataException($"git reflog returned a selector without a time: '{selector}'.");
        }

        return DateTimeOffset.FromUnixTimeSeconds(unix);
    }
}
