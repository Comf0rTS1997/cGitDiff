using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;

namespace cGitDiff.Core.Merge;

/// <summary>Runs merge, rebase, cherry-pick, revert and reset through git, reporting conflicts as a Stopped outcome.</summary>
public sealed class MergeService : IMergeService
{
    private const string ContinueSwitch = "--continue";
    private const string SkipSwitch = "--skip";
    private const string AbortSwitch = "--abort";
    private const string RevisionName = "A revision";

    private readonly IGitClientFactory clients;
    private readonly MergeOperationRunner runner;
    private readonly IStashAutostashService autostash;

    public MergeService(IGitClientFactory clients, MergeOperationRunner runner, IStashAutostashService autostash)
    {
        this.clients = clients;
        this.runner = runner;
        this.autostash = autostash;
    }

    public Task<MergeOperationOutcome> MergeAsync(RepoContext repo, string rev, MergeMode mode, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest("merge", "--no-edit", MergeSwitch(mode), MergeArgument.Require(rev, RevisionName));
        return runner.RunAsync(repo, WithoutEditor(request), cancellationToken);
    }

    public Task<MergeOperationOutcome> RebaseAsync(RepoContext repo, string onto, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest("rebase", MergeArgument.Require(onto, RevisionName));
        return runner.RunAsync(repo, WithoutEditor(request), cancellationToken);
    }

    public Task<MergeOperationOutcome> CherryPickAsync(RepoContext repo, GitObjectId commit, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest("cherry-pick", commit.ToString());
        return runner.RunAsync(repo, WithoutEditor(request), cancellationToken);
    }

    public Task<MergeOperationOutcome> RevertAsync(RepoContext repo, GitObjectId commit, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest("revert", "--no-edit", commit.ToString());
        return runner.RunAsync(repo, WithoutEditor(request), cancellationToken);
    }

    public async Task ResetAsync(RepoContext repo, string target, MergeResetMode mode, CancellationToken cancellationToken)
    {
        GitRequest request = repo.WriteRequest("reset", ResetSwitch(mode), MergeArgument.Require(target, RevisionName));
        await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<MergeOperationOutcome> ContinueAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken)
    {
        MergeOperationOutcome outcome = await runner.RunAsync(repo, WithoutEditor(repo.WriteRequest(VerbOf(kind), ContinueSwitch)), cancellationToken).ConfigureAwait(false);
        return await RestoreAutostashAsync(repo, outcome).ConfigureAwait(false);
    }

    public async Task<MergeOperationOutcome> SkipAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken)
    {
        if (kind == RepoStateKind.Merge)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "A merge cannot be skipped; continue or abort it.");
        }

        MergeOperationOutcome outcome = await runner.RunAsync(repo, WithoutEditor(repo.WriteRequest(VerbOf(kind), SkipSwitch)), cancellationToken).ConfigureAwait(false);
        return await RestoreAutostashAsync(repo, outcome).ConfigureAwait(false);
    }

    public async Task AbortAsync(RepoContext repo, RepoStateKind kind, CancellationToken cancellationToken)
    {
        GitRequest request = WithoutEditor(repo.WriteRequest(VerbOf(kind), AbortSwitch));
        await clients.For(repo).RunAsync(request, cancellationToken).ConfigureAwait(false);
        await autostash.RestoreKeptAsync(repo).ConfigureAwait(false);
    }

    private async Task<MergeOperationOutcome> RestoreAutostashAsync(RepoContext repo, MergeOperationOutcome outcome)
    {
        if (outcome != MergeOperationOutcome.Stopped)
        {
            await autostash.RestoreKeptAsync(repo).ConfigureAwait(false);
        }

        return outcome;
    }

    private static GitRequest WithoutEditor(GitRequest request)
    {
        return request with { Environment = MergeEnvironment.NoEditor };
    }

    private static string MergeSwitch(MergeMode mode)
    {
        return mode switch
        {
            MergeMode.Ff => "--ff",
            MergeMode.NoFf => "--no-ff",
            MergeMode.Squash => "--squash",
            MergeMode.FfOnly => "--ff-only",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
        };
    }

    private static string ResetSwitch(MergeResetMode mode)
    {
        return mode switch
        {
            MergeResetMode.Soft => "--soft",
            MergeResetMode.Mixed => "--mixed",
            MergeResetMode.Hard => "--hard",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
        };
    }

    private static string VerbOf(RepoStateKind kind)
    {
        return kind switch
        {
            RepoStateKind.Merge => "merge",
            RepoStateKind.Rebase => "rebase",
            RepoStateKind.CherryPick => "cherry-pick",
            RepoStateKind.Revert => "revert",
            RepoStateKind.Am => "am",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No unfinished operation of this kind can be continued."),
        };
    }
}
