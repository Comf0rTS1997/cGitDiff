using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Merge;

public sealed class MergeServiceRebaseTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Rebase_replays_the_branch_on_top_of_the_target()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        GitObjectId mainTip = repo.Head;
        repo.Checkout("side");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(mainTip.ToString(), repo.Git("rev-parse", "HEAD~1"));
        Assert.Equal("side", repo.Git("branch", "--show-current"));
    }

    [Fact]
    public async Task Rebase_onto_a_commit_the_branch_already_contains_reports_nothing_to_do()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CheckoutNew("side");
        repo.CommitFile("b.txt", "b\n", "side work");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.NothingToDo, outcome);
    }

    [Fact]
    public async Task Rebase_with_conflicts_stops_in_a_rebase_state()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        repo.Checkout("side");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Equal(RepoStateKind.Rebase, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Continue_after_resolving_finishes_the_rebase()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        repo.Checkout("side");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);
        OpsScenarios.ResolveConflictedFile(repo, "resolved\n");

        MergeOperationOutcome outcome = await ops.Merges.ContinueAsync(context, RepoStateKind.Rebase, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
        Assert.Equal("side edit", repo.Git("log", "-1", "--format=%s"));
    }

    [Fact]
    public async Task Continue_stops_again_when_the_next_commit_conflicts_too()
    {
        repo.CommitFile(OpsScenarios.ConflictFile, "base\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile(OpsScenarios.ConflictFile, "side one\n", "side one");
        repo.CommitFile(OpsScenarios.ConflictFile, "side two\n", "side two");
        repo.Checkout("main");
        repo.CommitFile(OpsScenarios.ConflictFile, "main\n", "main edit");
        repo.Checkout("side");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);
        OpsScenarios.ResolveConflictedFile(repo, "resolved one\n");

        MergeOperationOutcome outcome = await ops.Merges.ContinueAsync(context, RepoStateKind.Rebase, CancellationToken.None);

        RepoState state = await ops.States.ReadAsync(context, CancellationToken.None);
        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Equal(2, state.Step);
    }

    [Fact]
    public async Task Continue_with_conflicts_left_is_refused_and_the_rebase_stays_open()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        repo.Checkout("side");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);

        await Assert.ThrowsAsync<GitError>(() => ops.Merges.ContinueAsync(context, RepoStateKind.Rebase, CancellationToken.None));

        Assert.Equal(RepoStateKind.Rebase, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Skip_drops_the_conflicting_commit_and_finishes()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        GitObjectId mainTip = repo.Head;
        repo.Checkout("side");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);

        MergeOperationOutcome outcome = await ops.Merges.SkipAsync(context, RepoStateKind.Rebase, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(mainTip, repo.Head);
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Abort_restores_the_branch_to_where_it_was_before_the_rebase()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        repo.Checkout("side");
        GitObjectId sideTip = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);

        await ops.Merges.AbortAsync(context, RepoStateKind.Rebase, CancellationToken.None);

        Assert.Equal(sideTip, repo.Head);
        Assert.Equal("side", repo.Git("branch", "--show-current"));
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }
}
