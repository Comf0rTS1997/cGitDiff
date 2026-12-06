using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>Detects an unfinished merge, rebase, cherry-pick, revert, am or bisect by reading the worktree's git dir.</summary>
public sealed class RepoStateReader
{
    private const string RebaseMergeDir = "rebase-merge";
    private const string RebaseApplyDir = "rebase-apply";
    private const string ApplyingFile = "applying";
    private const string SequencerTodo = "sequencer/todo";
    private const string RevertVerb = "revert";
    private const string RevertHead = "REVERT_HEAD";
    private const string CherryPickHead = "CHERRY_PICK_HEAD";
    private const string MergeHead = "MERGE_HEAD";
    private const string BisectStart = "BISECT_START";
    private const string BisectLog = "BISECT_LOG";
    private const char CommentChar = '#';
    private const int NoSuchRefExitCode = 1;
    private const int UnknownRefExitCode = 128;

    private readonly IGitClientFactory? clients;

    /// <summary>Reads files only, which is enough unless the repository uses the reftable ref format.</summary>
    public RepoStateReader()
    {
    }

    /// <summary>Also asks git for HEAD and the pseudo-refs a reftable repository keeps out of the git dir.</summary>
    public RepoStateReader(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    public async Task<RepoState> ReadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        string gitDir = repo.GitDir;
        RepoHeadInfo head = await RepoFiles.ReadHeadAsync(gitDir, cancellationToken).ConfigureAwait(false);
        HashSet<string> pseudoRefs = [];

        if (RepoHeadResolver.IsStub(head) && clients is not null)
        {
            head = await RepoHeadResolver.ResolveAsync(clients.For(repo), repo, cancellationToken).ConfigureAwait(false);
            pseudoRefs = await ReadPseudoRefsAsync(clients.For(repo), repo, cancellationToken).ConfigureAwait(false);
        }

        bool bisecting = Exists(gitDir, BisectStart) || Exists(gitDir, BisectLog);

        RepoState? rebase = await ReadRebaseAsync(gitDir, head, bisecting, cancellationToken).ConfigureAwait(false);

        if (rebase is not null)
        {
            return rebase;
        }

        RepoStateKind kind = await ReadOperationKindAsync(gitDir, bisecting, pseudoRefs, cancellationToken).ConfigureAwait(false);
        return new RepoState(kind, bisecting, 0, 0, head, null, GitObjectId.Empty);
    }

    private static async Task<RepoState?> ReadRebaseAsync(string gitDir, RepoHeadInfo head, bool bisecting, CancellationToken cancellationToken)
    {
        string mergeDir = Path.Combine(gitDir, RebaseMergeDir);
        string applyDir = Path.Combine(gitDir, RebaseApplyDir);

        if (Directory.Exists(mergeDir))
        {
            int step = await RepoFiles.ReadIntAsync(Path.Combine(mergeDir, "msgnum"), cancellationToken).ConfigureAwait(false);
            int total = await RepoFiles.ReadIntAsync(Path.Combine(mergeDir, "end"), cancellationToken).ConfigureAwait(false);
            return await BuildRebaseAsync(RepoStateKind.Rebase, mergeDir, step, total, head, bisecting, cancellationToken).ConfigureAwait(false);
        }

        if (Directory.Exists(applyDir))
        {
            RepoStateKind kind = File.Exists(Path.Combine(applyDir, ApplyingFile)) ? RepoStateKind.Am : RepoStateKind.Rebase;
            int step = await RepoFiles.ReadIntAsync(Path.Combine(applyDir, "next"), cancellationToken).ConfigureAwait(false);
            int total = await RepoFiles.ReadIntAsync(Path.Combine(applyDir, "last"), cancellationToken).ConfigureAwait(false);
            return await BuildRebaseAsync(kind, applyDir, step, total, head, bisecting, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    private static async Task<RepoState> BuildRebaseAsync(
        RepoStateKind kind,
        string directory,
        int step,
        int total,
        RepoHeadInfo head,
        bool bisecting,
        CancellationToken cancellationToken)
    {
        string? headName = await RepoFiles.ReadTrimmedAsync(Path.Combine(directory, "head-name"), cancellationToken).ConfigureAwait(false);
        string? onto = await RepoFiles.ReadTrimmedAsync(Path.Combine(directory, "onto"), cancellationToken).ConfigureAwait(false);
        GitObjectId ontoId = onto is not null && GitObjectId.TryParse(onto, out GitObjectId parsed) ? parsed : GitObjectId.Empty;
        return new RepoState(kind, bisecting, step, total, head, headName, ontoId);
    }

    private static async Task<HashSet<string>> ReadPseudoRefsAsync(IGitClient client, RepoContext repo, CancellationToken cancellationToken)
    {
        string[] names = [RevertHead, CherryPickHead, MergeHead];
        var lookups = names.Select(name => client.RunAsync(
            repo.ReadRequest("rev-parse", "-q", "--verify", name) with { AcceptedExitCodes = [NoSuchRefExitCode, UnknownRefExitCode] },
            cancellationToken));
        GitResult[] results = await Task.WhenAll(lookups).ConfigureAwait(false);
        return names.Where((_, index) => results[index].ExitCode == 0).ToHashSet(StringComparer.Ordinal);
    }

    private static async Task<RepoStateKind> ReadOperationKindAsync(string gitDir, bool bisecting, HashSet<string> pseudoRefs, CancellationToken cancellationToken)
    {
        if (Exists(gitDir, RevertHead) || pseudoRefs.Contains(RevertHead))
        {
            return RepoStateKind.Revert;
        }

        if (Exists(gitDir, CherryPickHead) || pseudoRefs.Contains(CherryPickHead))
        {
            return RepoStateKind.CherryPick;
        }

        RepoStateKind? sequenced = await ReadSequencerKindAsync(gitDir, cancellationToken).ConfigureAwait(false);

        if (sequenced is not null)
        {
            return sequenced.Value;
        }

        if (Exists(gitDir, MergeHead) || pseudoRefs.Contains(MergeHead))
        {
            return RepoStateKind.Merge;
        }

        return bisecting ? RepoStateKind.Bisect : RepoStateKind.None;
    }

    private static async Task<RepoStateKind?> ReadSequencerKindAsync(string gitDir, CancellationToken cancellationToken)
    {
        string path = Path.Combine(gitDir, SequencerTodo);

        if (!File.Exists(path))
        {
            return null;
        }

        string? todo = await RepoFiles.ReadTrimmedAsync(path, cancellationToken).ConfigureAwait(false);
        string? first = todo?.Split('\n').FirstOrDefault(line => line.Length > 0 && line[0] != CommentChar);

        if (first is null)
        {
            return null;
        }

        return first.StartsWith(RevertVerb, StringComparison.Ordinal) ? RepoStateKind.Revert : RepoStateKind.CherryPick;
    }

    private static bool Exists(string gitDir, string name)
    {
        return File.Exists(Path.Combine(gitDir, name));
    }
}
