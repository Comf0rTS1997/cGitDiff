using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.History;

/// <summary>Streams every commit object of a repository into a Global layout with one git log, so the map can draw while git is still running.</summary>
public sealed class HistoryGlobalLoader
{
    private const int NoStashExitCode = 128;
    private const string StashRef = "refs/stash";
    private const string NoSignatureOutput = "--no-show-signature";
    private const string IgnoreMissing = "--ignore-missing";
    private const string EndOfRevisions = "--";
    private const string StashFileFormat = "--format=%x01%H";

    private readonly IGitClientFactory clients;

    public HistoryGlobalLoader(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    /// <summary>Reads the stashes with two git calls at once: the reflog of the stash ref lists every stash commit, newest first, and a second listing counts the files of all of them.</summary>
    public async Task<HistoryGlobalStashPlan> ReadStashesAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Task<GitResult> listing = RunStashAsync(repo, cancellationToken, "-z", HistoryLogFormat.FormatArgument);
        Task<GitResult> files = RunStashAsync(repo, cancellationToken, "--first-parent", "-m", "--name-only", StashFileFormat);
        GitResult result = await listing.ConfigureAwait(false);
        GitResult counted = await files.ConfigureAwait(false);

        if (result.ExitCode != 0 || result.Stdout.IsEmpty)
        {
            return HistoryGlobalStashPlan.Empty;
        }

        var parser = new HistoryLogParser(new HistoryTextInterner());
        var headers = new List<HistoryCommitHeader>();

        foreach (Range range in SplitRecords(result.Stdout.Span))
        {
            HistoryCommitHeader? header = parser.TryParse(result.Stdout.Span[range]);

            if (header is not null)
            {
                headers.Add(header);
            }
        }

        HistoryGlobalStashPlan plan = HistoryGlobalStashPlan.FromHeaders(headers);

        if (counted.ExitCode == 0)
        {
            foreach ((GitObjectId id, int count) in HistoryGlobalStashFileCounts.Parse(counted.Stdout.Span))
            {
                plan.FileCounts[id] = count;
            }
        }

        return plan;
    }

    private Task<GitResult> RunStashAsync(RepoContext repo, CancellationToken cancellationToken, params string[] options)
    {
        string[] arguments = ["log", "--no-color", "--decorate=no", NoSignatureOutput, "--walk-reflogs", .. options, StashRef, EndOfRevisions];
        GitRequest request = repo.ReadRequest(arguments) with { AcceptedExitCodes = [NoStashExitCode] };
        return clients.For(repo).RunAsync(request, cancellationToken);
    }

    /// <summary>Streams the log into the layout in batches and marks the layout complete at the end.</summary>
    public async Task LoadAsync(RepoContext repo, HistoryGlobalLayout layout, HistoryGlobalStashPlan stashes, CancellationToken cancellationToken)
    {
        IReadOnlyList<GitObjectId> worktreeHeads = await HistoryWorktreeHeads.ReadDetachedAsync(repo, cancellationToken).ConfigureAwait(false);
        GitRequest request = repo.ReadRequest([.. Arguments(worktreeHeads)]) with { Delimiter = GitDelimiter.Nul };
        var parser = new HistoryLogParser(new HistoryTextInterner());
        var pump = new HistoryGlobalPump(layout, stashes);

        await foreach (GitRecord record in clients.For(repo).StreamAsync(request, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            HistoryCommitHeader? header = parser.TryParse(record.Span);

            if (header is not null)
            {
                pump.Add(header);
            }
        }

        pump.Finish();
    }

    internal static IReadOnlyList<string> Arguments(IReadOnlyList<GitObjectId> worktreeHeads)
    {
        var args = new List<string>
        {
            "log", "--no-color", "--decorate=no", NoSignatureOutput, "-z", HistoryLogFormat.FormatArgument,
            "--topo-order", "--branches", "--remotes", "--tags", IgnoreMissing, "HEAD",
        };

        args.AddRange(worktreeHeads.Select(head => head.ToString()));
        args.Add("--reflog");
        args.Add(EndOfRevisions);
        return args;
    }

    private static IEnumerable<Range> SplitRecords(ReadOnlySpan<byte> stdout)
    {
        var ranges = new List<Range>();
        int start = 0;

        for (int i = 0; i < stdout.Length; i++)
        {
            if (stdout[i] == GitRecord.NulSeparator)
            {
                if (i > start)
                {
                    ranges.Add(start..i);
                }

                start = i + 1;
            }
        }

        if (start < stdout.Length)
        {
            ranges.Add(start..stdout.Length);
        }

        return ranges;
    }
}
