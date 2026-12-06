using System.Globalization;
using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Bisect;

/// <summary>Runs git bisect for one worktree and reads the resulting state back from the repository.</summary>
public sealed class BisectService : IBisectService
{
    private const int NotAncestorExitCode = 1;
    private const int SkippedOnlyExitCode = 2;
    private const int ShortIdLength = 7;
    private const int FewestInPlay = 2;
    private const string NotOnOneLineText = "These two commits are not on one line of history; pick a commit and one of its ancestors.";
    private const string SameCommitText = "Pick two different commits.";
    private const string AlreadyBisectingText = "A bisect is already running in this worktree.";
    private const string NotBisectingText = "This worktree is not bisecting.";
    private const string NotStartedText = "git did not start a bisect.";
    private const string UnfinishedFormat = "Finish or abort the {0} first.";
    private const string NotAncestorFormat = "{0} is not an ancestor of {1}; pick a commit and one of its ancestors.";
    private const string NothingBetweenFormat = "There is nothing between {0} and {1} to test.";

    private readonly IGitClientFactory clients;
    private readonly RepoStateReader states;
    private readonly BisectStateReader reader;
    private readonly BisectAutostash autostash;

    public BisectService(IGitClientFactory clients, RepoStateReader states, BisectStateReader reader, BisectAutostash autostash)
    {
        this.clients = clients;
        this.states = states;
        this.reader = reader;
        this.autostash = autostash;
    }

    public Task<BisectState?> ReadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        return reader.ReadAsync(repo, cancellationToken);
    }

    public async Task<BisectPlan> PlanBetweenAsync(RepoContext repo, GitObjectId first, GitObjectId second, CancellationToken cancellationToken)
    {
        if (first == second)
        {
            throw BisectRefusal.Error(SameCommitText);
        }

        if (await IsAncestorAsync(repo, first, second, cancellationToken).ConfigureAwait(false))
        {
            return await PlanAsync(repo, first, second, cancellationToken).ConfigureAwait(false);
        }

        if (await IsAncestorAsync(repo, second, first, cancellationToken).ConfigureAwait(false))
        {
            return await PlanAsync(repo, second, first, cancellationToken).ConfigureAwait(false);
        }

        throw BisectRefusal.Error(NotOnOneLineText);
    }

    public async Task<BisectPlan> PlanAsync(RepoContext repo, GitObjectId good, GitObjectId bad, CancellationToken cancellationToken)
    {
        await EnsureIdleAsync(repo, cancellationToken).ConfigureAwait(false);

        if (good == bad)
        {
            throw BisectRefusal.Error(SameCommitText);
        }

        if (!await IsAncestorAsync(repo, good, bad, cancellationToken).ConfigureAwait(false))
        {
            throw BisectRefusal.Error(string.Format(CultureInfo.InvariantCulture, NotAncestorFormat, Short(good), Short(bad)));
        }

        int inPlay = await CountInPlayAsync(repo, good, bad, cancellationToken).ConfigureAwait(false);

        if (inPlay < FewestInPlay)
        {
            throw BisectRefusal.Error(string.Format(CultureInfo.InvariantCulture, NothingBetweenFormat, Short(good), Short(bad)));
        }

        IReadOnlyDictionary<GitObjectId, HistoryCommitHeader> headers = await reader.ReadHeadersAsync(repo, [good, bad], cancellationToken).ConfigureAwait(false);
        return new BisectPlan(headers[good], headers[bad], inPlay - 1, BisectSteps.Estimate(inPlay));
    }

    public async Task<BisectState> StartAsync(RepoContext repo, GitObjectId good, GitObjectId bad, CancellationToken cancellationToken)
    {
        await EnsureIdleAsync(repo, cancellationToken).ConfigureAwait(false);
        await autostash.StashAsync(repo, cancellationToken).ConfigureAwait(false);

        try
        {
            await RunAsync(repo, ["bisect", "start", bad.ToString(), good.ToString()], [], cancellationToken).ConfigureAwait(false);
            return await reader.ReadAsync(repo, cancellationToken).ConfigureAwait(false) ?? throw BisectRefusal.Error(NotStartedText);
        }
        catch (Exception error) when (error is GitError or OperationCanceledException)
        {
            await UndoStartAsync(repo).ConfigureAwait(false);
            throw;
        }
    }

    public async Task<BisectState> MarkAsync(RepoContext repo, BisectVerdict verdict, GitObjectId? rev, CancellationToken cancellationToken)
    {
        RepoState state = await states.ReadAsync(repo, cancellationToken).ConfigureAwait(false);

        if (!state.IsBisecting)
        {
            throw BisectRefusal.Error(NotBisectingText);
        }

        BisectTerms terms = await reader.ReadTermsAsync(repo, cancellationToken).ConfigureAwait(false);
        string[] arguments = rev is { } id ? ["bisect", terms.TermOf(verdict), id.ToString()] : ["bisect", terms.TermOf(verdict)];

        // Git exits 2 when only skipped commits are left, which is a result and not a failure.
        await RunAsync(repo, arguments, [SkippedOnlyExitCode], cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(repo, cancellationToken).ConfigureAwait(false) ?? throw BisectRefusal.Error(NotBisectingText);
    }

    public async Task<BisectEndResult> EndAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        RepoState state = await states.ReadAsync(repo, cancellationToken).ConfigureAwait(false);
        string? startedFrom = null;

        if (state.IsBisecting)
        {
            startedFrom = await reader.ReadStartedFromAsync(repo, cancellationToken).ConfigureAwait(false);
            await RunAsync(repo, ["bisect", "reset"], [], cancellationToken).ConfigureAwait(false);
        }

        (BisectStashOutcome outcome, string? note) = await autostash.RestoreAsync(repo).ConfigureAwait(false);
        return new BisectEndResult(BranchNameOf(startedFrom), outcome, note);
    }

    public async Task<BisectStashRestore> RestoreStashAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        RepoState state = await states.ReadAsync(repo, cancellationToken).ConfigureAwait(false);

        // A bisect that is running, or being started again in a terminal, still owns its stash.
        return state.IsBisecting ? new BisectStashRestore(BisectStashOutcome.NotUsed, null) : await autostash.RestoreAsync(repo).ConfigureAwait(false);
    }

    private static string Short(GitObjectId id)
    {
        return id.ToShortString(ShortIdLength);
    }

    private static string? BranchNameOf(string? startedFrom)
    {
        return string.IsNullOrEmpty(startedFrom) || GitObjectId.TryParse(startedFrom, out _) ? null : startedFrom;
    }

    private static string KindName(RepoStateKind kind)
    {
        return kind switch
        {
            RepoStateKind.CherryPick => "cherry-pick",
            RepoStateKind.Am => "patch series",
            _ => kind.ToString().ToLowerInvariant(),
        };
    }

    private async Task EnsureIdleAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        RepoState state = await states.ReadAsync(repo, cancellationToken).ConfigureAwait(false);

        if (state.IsInProgress)
        {
            throw BisectRefusal.Error(string.Format(CultureInfo.InvariantCulture, UnfinishedFormat, KindName(state.Kind)));
        }

        if (state.IsBisecting)
        {
            throw BisectRefusal.Error(AlreadyBisectingText);
        }
    }

    private async Task<bool> IsAncestorAsync(RepoContext repo, GitObjectId ancestor, GitObjectId descendant, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("merge-base", "--is-ancestor", ancestor.ToString(), descendant.ToString()) with { AcceptedExitCodes = [NotAncestorExitCode] };
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    private async Task<int> CountInPlayAsync(RepoContext repo, GitObjectId good, GitObjectId bad, CancellationToken cancellationToken)
    {
        GitRequest request = repo.ReadRequest("rev-list", "--count", bad.ToString(), "--not", good.ToString());
        GitResult result = await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        return int.Parse(result.StdoutText.Trim(), CultureInfo.InvariantCulture);
    }

    private async Task RunAsync(RepoContext repo, string[] arguments, IReadOnlyCollection<int> acceptedExitCodes, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest(arguments) with { AcceptedExitCodes = acceptedExitCodes };
        await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task UndoStartAsync(RepoContext repo)
    {
        await RunAsync(repo, ["bisect", "reset"], [], CancellationToken.None).ConfigureAwait(false);
        await autostash.RestoreAsync(repo).ConfigureAwait(false);
    }
}
