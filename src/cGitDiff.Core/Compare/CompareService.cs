using System.Globalization;
using System.Runtime.CompilerServices;
using cGitDiff.Core.Blame;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;

namespace cGitDiff.Core.Compare;

/// <summary>Counts, lists and diffs a comparison with a few git calls and no process per commit or file.</summary>
public sealed class CompareService : ICompareService
{
    private const int NoMergeBaseExitCode = 1;
    private const char CountSeparator = '\t';

    private readonly IGitClientFactory clients;
    private readonly IHistoryLogService logs;
    private readonly IDiffService diffs;
    private readonly IStatusService status;

    public CompareService(IGitClientFactory clients, IHistoryLogService logs, IDiffService diffs, IStatusService status)
    {
        this.clients = clients;
        this.logs = logs;
        this.diffs = diffs;
        this.status = status;
    }

    public async Task<CompareSummary> GetSummaryAsync(RepoContext repo, CompareSpec spec, CancellationToken cancellationToken)
    {
        GitObjectId from = await ResolveAsync(repo, spec.From, cancellationToken).ConfigureAwait(false);

        if (spec.To is null)
        {
            return new CompareSummary(from, null, null, 0, 0);
        }

        GitObjectId to = await ResolveAsync(repo, spec.To, cancellationToken).ConfigureAwait(false);
        Task<(int Left, int Right)> counts = CountAsync(repo, from, to, cancellationToken);
        Task<GitObjectId?> mergeBase = MergeBaseAsync(repo, from, to, cancellationToken);
        (int left, int right) = await counts.ConfigureAwait(false);
        return new CompareSummary(from, to, await mergeBase.ConfigureAwait(false), left, right);
    }

    public async IAsyncEnumerable<HistoryCommitBatch> StreamSideAsync(RepoContext repo, CompareSummary summary, CompareSide side, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (summary.To is not { } to)
        {
            yield return new HistoryCommitBatch([], true);
            yield break;
        }

        string range = side == CompareSide.LeftOnly ? $"{to}..{summary.From}" : $"{summary.From}..{to}";
        var query = new HistoryLogQuery { Scope = HistoryLogScope.Refs, Refs = [range] };

        await foreach (HistoryCommitBatch batch in logs.StreamAsync(repo, query, cancellationToken).ConfigureAwait(false))
        {
            yield return batch;
        }
    }

    public async Task<IReadOnlyList<CompareFile>> GetFilesAsync(RepoContext repo, CompareSummary summary, bool threeDot, CancellationToken cancellationToken)
    {
        IReadOnlyList<DiffFileChange> changes = await diffs.GetChangesAsync(repo, summary.TargetFor(threeDot), cancellationToken).ConfigureAwait(false);
        var files = changes.Select(change => new CompareFile(change, false)).ToList();

        if (summary.IsWorkingTree)
        {
            await AddUntrackedAsync(repo, files, cancellationToken).ConfigureAwait(false);
        }

        return files;
    }

    private async Task AddUntrackedAsync(RepoContext repo, List<CompareFile> files, CancellationToken cancellationToken)
    {
        StatusWorkingTree current = await status.GetStatusAsync(repo, StatusUntrackedMode.All, cancellationToken).ConfigureAwait(false);
        var known = files.Select(file => file.Change.Path).ToHashSet(StringComparer.Ordinal);

        foreach (StatusEntry entry in current.Entries.Where(entry => entry.IsUntracked && known.Add(entry.Path)))
        {
            files.Add(new CompareFile(new DiffFileChange(entry.Path, null, DiffFileChangeStatus.Added, false, null, null, null, null), true));
        }

        files.Sort((left, right) => string.CompareOrdinal(left.Change.Path, right.Change.Path));
    }

    private async Task<GitObjectId> ResolveAsync(RepoContext repo, string revision, CancellationToken cancellationToken)
    {
        GitObjectId? id = await logs.ResolveAsync(repo, revision, cancellationToken).ConfigureAwait(false);
        return id ?? throw new BlameRevisionNotFoundException(revision);
    }

    private async Task<(int Left, int Right)> CountAsync(RepoContext repo, GitObjectId from, GitObjectId to, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("rev-list", "--left-right", "--count", $"{from}...{to}");
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        string[] parts = result.StdoutText.Trim().Split(CountSeparator);

        if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int left) || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int right))
        {
            throw new FormatException($"Unexpected rev-list count output: '{result.StdoutText.Trim()}'.");
        }

        return (left, right);
    }

    private async Task<GitObjectId?> MergeBaseAsync(RepoContext repo, GitObjectId from, GitObjectId to, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("merge-base", from.ToString(), to.ToString()) with { AcceptedExitCodes = [NoMergeBaseExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        string firstLine = result.StdoutText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;
        return GitObjectId.TryParse(firstLine, out GitObjectId id) ? id : null;
    }
}
