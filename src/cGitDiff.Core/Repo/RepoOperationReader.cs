using cGitDiff.Core.Git;

namespace cGitDiff.Core.Repo;

/// <summary>Reads the branch, onto commit, stopped commit and merge head of the operation a worktree is stopped in, with one git call for every short id and subject.</summary>
public sealed class RepoOperationReader
{
    private const string RebaseHeadRef = "REBASE_HEAD";
    private const string CherryPickHeadRef = "CHERRY_PICK_HEAD";
    private const string RevertHeadRef = "REVERT_HEAD";
    private const string MergeHeadRef = "MERGE_HEAD";
    private const string MergeMessageFile = "MERGE_MSG";
    private const string StoppedShaFile = "rebase-merge/stopped-sha";
    private const string LocalBranchPrefix = "refs/heads/";
    private const string DetachedHeadText = "detached HEAD";
    private const char Quote = '\'';
    private const char RecordSeparator = '\0';
    private const char FieldSeparator = '\n';
    private const int FieldCount = 3;
    private const int MissingRefExitCode = 1;
    private const int UnknownObjectExitCode = 128;

    private readonly IGitClientFactory clients;

    public RepoOperationReader(IGitClientFactory clients)
    {
        this.clients = clients;
    }

    /// <summary>Takes the state the monitor already read; when nothing is in progress it answers without touching git.</summary>
    public async Task<RepoOperationDetails> ReadAsync(RepoContext repo, RepoState state, CancellationToken cancellationToken)
    {
        if (!state.IsInProgress)
        {
            return RepoOperationDetails.None;
        }

        bool reftable = RepoHeadResolver.IsStub(await RepoFiles.ReadHeadAsync(repo.GitDir, cancellationToken).ConfigureAwait(false));
        GitObjectId onto = state.Kind == RepoStateKind.Rebase ? state.RebaseOnto : GitObjectId.Empty;
        GitObjectId stopped = await ReadStoppedIdAsync(repo, state.Kind, reftable, cancellationToken).ConfigureAwait(false);
        bool merging = state.Kind == RepoStateKind.Merge;
        GitObjectId mergeHead = merging ? await ReadPseudoRefAsync(repo, MergeHeadRef, reftable, cancellationToken).ConfigureAwait(false) : GitObjectId.Empty;
        string? mergeName = merging ? await ReadMergeHeadNameAsync(repo.GitDir, cancellationToken).ConfigureAwait(false) : null;
        IReadOnlyDictionary<GitObjectId, RepoOperationCommit> commits = await DescribeAsync(repo, [onto, stopped, mergeHead], cancellationToken).ConfigureAwait(false);

        return new RepoOperationDetails(
            state.Kind == RepoStateKind.Rebase ? BranchOf(state.RebaseHeadName) : null,
            commits.GetValueOrDefault(onto),
            commits.GetValueOrDefault(stopped),
            mergeName,
            commits.GetValueOrDefault(mergeHead));
    }

    internal static string? BranchOf(string? headName)
    {
        if (string.IsNullOrEmpty(headName) || headName == DetachedHeadText)
        {
            return null;
        }

        return headName.StartsWith(LocalBranchPrefix, StringComparison.Ordinal) ? headName[LocalBranchPrefix.Length..] : headName;
    }

    // The name inside the first quotes of the subject git wrote for the merge: Merge branch 'x', Merge tag 'v1', Merge remote-tracking branch 'origin/x'.
    internal static string? MergeHeadNameOf(string? message)
    {
        string? subject = message?.Split(FieldSeparator)[0];
        int open = subject?.IndexOf(Quote) ?? -1;
        int close = open < 0 ? -1 : subject!.IndexOf(Quote, open + 1);
        return close > open + 1 ? subject![(open + 1)..close] : null;
    }

    private async Task<GitObjectId> ReadStoppedIdAsync(RepoContext repo, RepoStateKind kind, bool reftable, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case RepoStateKind.CherryPick:
                return await ReadPseudoRefAsync(repo, CherryPickHeadRef, reftable, cancellationToken).ConfigureAwait(false);
            case RepoStateKind.Revert:
                return await ReadPseudoRefAsync(repo, RevertHeadRef, reftable, cancellationToken).ConfigureAwait(false);
            case RepoStateKind.Rebase:
                GitObjectId conflicted = await ReadPseudoRefAsync(repo, RebaseHeadRef, reftable, cancellationToken).ConfigureAwait(false);
                return conflicted.IsEmpty ? await ReadIdFileAsync(Path.Combine(repo.GitDir, StoppedShaFile), cancellationToken).ConfigureAwait(false) : conflicted;
            default:
                return GitObjectId.Empty;
        }
    }

    // A files repository keeps the pseudo-ref in the git dir; a reftable one keeps it in its tables, so git is asked.
    private async Task<GitObjectId> ReadPseudoRefAsync(RepoContext repo, string name, bool reftable, CancellationToken cancellationToken)
    {
        if (!reftable)
        {
            return await ReadIdFileAsync(Path.Combine(repo.GitDir, name), cancellationToken).ConfigureAwait(false);
        }

        GitRequest request = repo.ReadRequest("rev-parse", "-q", "--verify", name) with { AcceptedExitCodes = [MissingRefExitCode, UnknownObjectExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 && GitObjectId.TryParse(result.StdoutText.Trim(), out GitObjectId id) ? id : GitObjectId.Empty;
    }

    private static async Task<GitObjectId> ReadIdFileAsync(string path, CancellationToken cancellationToken)
    {
        string? text = await RepoFiles.ReadTrimmedAsync(path, cancellationToken).ConfigureAwait(false);
        string? firstLine = text?.Split(FieldSeparator)[0].Trim();
        return firstLine is not null && GitObjectId.TryParse(firstLine, out GitObjectId id) ? id : GitObjectId.Empty;
    }

    private static async Task<string?> ReadMergeHeadNameAsync(string gitDir, CancellationToken cancellationToken)
    {
        string? message = await RepoFiles.ReadTrimmedAsync(Path.Combine(gitDir, MergeMessageFile), cancellationToken).ConfigureAwait(false);
        return MergeHeadNameOf(message);
    }

    private async Task<IReadOnlyDictionary<GitObjectId, RepoOperationCommit>> DescribeAsync(RepoContext repo, GitObjectId[] ids, CancellationToken cancellationToken)
    {
        string[] wanted = [.. ids.Where(id => !id.IsEmpty).Distinct().Select(id => id.ToString())];
        var commits = new Dictionary<GitObjectId, RepoOperationCommit>();

        if (wanted.Length == 0)
        {
            return commits;
        }

        // An id git does not know is left out, so the bar names what it can and the rest stays null.
        GitRequest request = repo.ReadRequest(["log", "--no-walk=unsorted", "--ignore-missing", "-z", "--format=%H%n%h%n%s", .. wanted, "--"]) with { AcceptedExitCodes = [UnknownObjectExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);

        foreach (string record in result.StdoutText.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] fields = record.Split(FieldSeparator, FieldCount);

            if (fields.Length == FieldCount && GitObjectId.TryParse(fields[0].Trim(), out GitObjectId id))
            {
                commits[id] = new RepoOperationCommit(id, fields[1], fields[2]);
            }
        }

        return commits;
    }
}
