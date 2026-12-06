using System.Globalization;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Bisect;

/// <summary>Reads a running bisect from the git dir and refs/bisect, so the state survives a restart of the app.</summary>
public sealed class BisectStateReader
{
    private const string RefsPrefix = "refs/bisect/";
    private const string SkipRefPrefix = "skip-";
    private const string StartFile = "BISECT_START";
    private const string TermsFile = "BISECT_TERMS";
    private const string ExpectedFile = "BISECT_EXPECTED_REV";
    private const string LogFile = "BISECT_LOG";
    private const string RefFormat = "--format=%(objectname) %(refname)";
    private const string LogMarkerFormat = "# {0}: [";
    private const char RefFieldSeparator = ' ';
    private const char RefNameDash = '-';
    private const char LogIdEnd = ']';
    private const char LineFeed = '\n';
    private const int BadTermLine = 0;
    private const int GoodTermLine = 1;
    private const int TermLineCount = 2;

    private readonly IGitClientFactory clients;
    private readonly RepoStateReader states;

    public BisectStateReader(IGitClientFactory clients, RepoStateReader states)
    {
        this.clients = clients;
        this.states = states;
    }

    /// <summary>The bisect the worktree is in, or null when it is not bisecting or the bisect has no bad and good commit yet.</summary>
    public async Task<BisectState?> ReadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        RepoState repoState = await states.ReadAsync(repo, cancellationToken).ConfigureAwait(false);

        if (!repoState.IsBisecting)
        {
            return null;
        }

        BisectTerms terms = await ReadTermsAsync(repo, cancellationToken).ConfigureAwait(false);
        BisectRefSet refs = await ReadRefsAsync(repo, terms, cancellationToken).ConfigureAwait(false);

        if (refs.Bad.IsEmpty || refs.Goods.Count == 0)
        {
            return null;
        }

        IReadOnlyList<GitObjectId> candidates = await ListCandidatesAsync(repo, refs, cancellationToken).ConfigureAwait(false);
        return await BuildAsync(repo, repoState, terms, refs, candidates, cancellationToken).ConfigureAwait(false);
    }

    public async Task<BisectTerms> ReadTermsAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        string? text = await RepoFiles.ReadTrimmedAsync(Path.Combine(repo.GitDir, TermsFile), cancellationToken).ConfigureAwait(false);
        string[] lines = text?.Split(LineFeed, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        return lines.Length < TermLineCount ? BisectTerms.Default : new BisectTerms(lines[GoodTermLine], lines[BadTermLine]);
    }

    /// <summary>The branch name, or the commit id, the bisect was started on; null when the file is missing.</summary>
    public Task<string?> ReadStartedFromAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return RepoFiles.ReadTrimmedAsync(Path.Combine(repo.GitDir, StartFile), cancellationToken);
    }

    private static BisectPhase PhaseOf(BisectRefSet refs, IReadOnlyList<GitObjectId> candidates)
    {
        if (candidates.Count == 1 && candidates[0] == refs.Bad)
        {
            return BisectPhase.FirstBadFound;
        }

        bool anyUntested = candidates.Any(candidate => candidate != refs.Bad && !refs.Skips.Contains(candidate));
        return anyUntested ? BisectPhase.Testing : BisectPhase.SkippedOnly;
    }

    private static IEnumerable<string> RevListArguments(GitObjectId include, IEnumerable<GitObjectId> exclude)
    {
        yield return include.ToString();
        yield return "--not";

        foreach (GitObjectId id in exclude)
        {
            yield return id.ToString();
        }
    }

    private static bool TryParseLoggedId(string line, int start, out GitObjectId id)
    {
        int end = line.IndexOf(LogIdEnd, start);
        id = default;
        return end > start && GitObjectId.TryParse(line.AsSpan(start, end - start), out id);
    }

    private async Task<BisectState> BuildAsync(
        RepoContext repo,
        RepoState repoState,
        BisectTerms terms,
        BisectRefSet refs,
        IReadOnlyList<GitObjectId> candidates,
        CancellationToken cancellationToken)
    {
        BisectPhase phase = PhaseOf(refs, candidates);
        bool testing = phase == BisectPhase.Testing;
        GitObjectId test = testing ? await ReadTestCommitAsync(repo, repoState, cancellationToken).ConfigureAwait(false) : GitObjectId.Empty;
        GitObjectId lastGood = await ReadLastGoodAsync(repo, terms, refs, cancellationToken).ConfigureAwait(false);
        Task<int> reaches = testing ? CountReachedAsync(repo, refs, test, cancellationToken) : Task.FromResult(0);
        Task<IReadOnlyDictionary<GitObjectId, HistoryCommitHeader>> headers = ReadHeadersAsync(repo, [test, lastGood, refs.Bad], cancellationToken);
        string? startedFrom = await ReadStartedFromAsync(repo, cancellationToken).ConfigureAwait(false);

        int reached = await reaches.ConfigureAwait(false);
        int left = testing ? Math.Max(0, reached - 1) : 0;
        int right = testing ? Math.Max(0, candidates.Count - reached - 1) : 0;
        int steps = testing ? BisectSteps.Estimate(candidates.Count) : 0;
        IReadOnlyList<GitObjectId> possible = phase == BisectPhase.SkippedOnly ? candidates : [];

        return new BisectState(
            terms,
            refs.Bad,
            refs.Goods,
            refs.Skips,
            lastGood,
            candidates.ToHashSet(),
            phase,
            test,
            left,
            right,
            steps,
            possible,
            startedFrom,
            await headers.ConfigureAwait(false));
    }

    private async Task<BisectRefSet> ReadRefsAsync(RepoContext repo, BisectTerms terms, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("for-each-ref", RefFormat, RefsPrefix) with { Delimiter = GitDelimiter.LineFeed };
        var refs = new BisectRefSet();

        await foreach (GitRecord record in clients.For(repo).StreamAsync(request, cancellationToken).ConfigureAwait(false))
        {
            string line = record.Text;
            int separator = line.IndexOf(RefFieldSeparator);

            if (separator > 0 && GitObjectId.TryParse(line.AsSpan(0, separator), out GitObjectId id))
            {
                refs.Add(line[(separator + 1 + RefsPrefix.Length)..], id, terms);
            }
        }

        return refs;
    }

    private async Task<IReadOnlyList<GitObjectId>> ListCandidatesAsync(RepoContext repo, BisectRefSet refs, CancellationToken cancellationToken)
    {
        string[] arguments = ["rev-list", .. RevListArguments(refs.Bad, refs.Goods)];
        GitRequest request = repo.ReadRequest(arguments) with { Delimiter = GitDelimiter.LineFeed };
        var candidates = new List<GitObjectId>();

        await foreach (GitRecord record in clients.For(repo).StreamAsync(request, cancellationToken).ConfigureAwait(false))
        {
            if (GitObjectId.TryParse(record.Span, out GitObjectId id))
            {
                candidates.Add(id);
            }
        }

        return candidates;
    }

    private async Task<int> CountReachedAsync(RepoContext repo, BisectRefSet refs, GitObjectId test, CancellationToken cancellationToken)
    {
        string[] arguments = ["rev-list", "--count", .. RevListArguments(test, refs.Goods)];
        GitResult result = await clients.For(repo).RunAsync(repo.ReadRequest(arguments), cancellationToken).ConfigureAwait(false);
        return int.Parse(result.StdoutText.Trim(), CultureInfo.InvariantCulture);
    }

    private async Task<GitObjectId> ReadTestCommitAsync(RepoContext repo, RepoState repoState, CancellationToken cancellationToken)
    {
        string? expected = await RepoFiles.ReadTrimmedAsync(Path.Combine(repo.GitDir, ExpectedFile), cancellationToken).ConfigureAwait(false);
        return expected is not null && GitObjectId.TryParse(expected, out GitObjectId id) ? id : repoState.Head.Id;
    }

    private async Task<GitObjectId> ReadLastGoodAsync(RepoContext repo, BisectTerms terms, BisectRefSet refs, CancellationToken cancellationToken)
    {
        string? log = await RepoFiles.ReadTrimmedAsync(Path.Combine(repo.GitDir, LogFile), cancellationToken).ConfigureAwait(false);
        string marker = string.Format(CultureInfo.InvariantCulture, LogMarkerFormat, terms.Good);
        GitObjectId last = GitObjectId.Empty;

        foreach (string line in log?.Split(LineFeed) ?? [])
        {
            if (line.StartsWith(marker, StringComparison.Ordinal) && TryParseLoggedId(line, marker.Length, out GitObjectId id) && refs.Goods.Contains(id))
            {
                last = id;
            }
        }

        return last.IsEmpty ? refs.Goods.First() : last;
    }

    /// <summary>Reads the headers of the commits in one git call; ids that do not resolve are left out.</summary>
    public async Task<IReadOnlyDictionary<GitObjectId, HistoryCommitHeader>> ReadHeadersAsync(RepoContext repo, IReadOnlyList<GitObjectId> ids, CancellationToken cancellationToken)
    {
        string[] wanted = ids.Where(id => !id.IsEmpty).Distinct().Select(id => id.ToString()).ToArray();
        var headers = new Dictionary<GitObjectId, HistoryCommitHeader>();

        if (wanted.Length == 0)
        {
            return headers;
        }

        string[] arguments = ["log", "--no-color", "--no-show-signature", "--decorate=no", "--no-walk", "-z", HistoryLogFormat.FormatArgument, .. wanted, "--"];
        GitRequest request = repo.ReadRequest(arguments) with { Delimiter = GitDelimiter.Nul };
        var parser = new HistoryLogParser(new HistoryTextInterner());

        await foreach (GitRecord record in clients.For(repo).StreamAsync(request, cancellationToken).ConfigureAwait(false))
        {
            HistoryCommitHeader? header = parser.TryParse(record.Span);

            if (header is not null)
            {
                headers[header.Id] = header;
            }
        }

        return headers;
    }

    private sealed class BisectRefSet
    {
        public GitObjectId Bad { get; private set; }

        public HashSet<GitObjectId> Goods { get; } = [];

        public HashSet<GitObjectId> Skips { get; } = [];

        public void Add(string name, GitObjectId id, BisectTerms terms)
        {
            if (name == terms.Bad)
            {
                Bad = id;
            }
            else if (name.StartsWith(terms.Good + RefNameDash, StringComparison.Ordinal))
            {
                Goods.Add(id);
            }
            else if (name.StartsWith(SkipRefPrefix, StringComparison.Ordinal))
            {
                Skips.Add(id);
            }
        }
    }
}
