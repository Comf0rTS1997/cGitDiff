using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Merge;

/// <summary>A cancel that arrives after git already finished must report what git did, not that the operation was cancelled.</summary>
public sealed class MergeCancelAfterGitFinishedTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly CancellationTokenSource cancel = new();

    public void Dispose()
    {
        cancel.Dispose();
        repo.Dispose();
    }

    [Fact]
    public async Task A_merge_that_finished_is_completed_even_when_the_cancel_arrived_while_it_ran()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        MergeService merges = ServiceThatCancelsAfter("merge");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await merges.MergeAsync(context, "side", MergeMode.NoFf, cancel.Token);

        Assert.True(cancel.IsCancellationRequested);
        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(2, OpsScenarios.ParentCount(repo, "HEAD"));
    }

    [Fact]
    public async Task A_merge_that_stopped_on_a_conflict_is_stopped_even_when_the_cancel_arrived_while_it_ran()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        MergeService merges = ServiceThatCancelsAfter("merge");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await merges.MergeAsync(context, "side", MergeMode.NoFf, cancel.Token);

        Assert.True(cancel.IsCancellationRequested);
        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Equal(RepoStateKind.Merge, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task A_cherry_pick_that_finished_is_completed_even_when_the_cancel_arrived_while_it_ran()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CheckoutNew("side");
        GitObjectId picked = repo.CommitFile("b.txt", "b\n", "side work");
        repo.Checkout("main");
        MergeService merges = ServiceThatCancelsAfter("cherry-pick");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await merges.CherryPickAsync(context, picked, cancel.Token);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal("side work", repo.Git("log", "-1", "--format=%s"));
    }

    [Fact]
    public async Task A_cancel_before_git_starts_is_still_a_cancel_and_changes_nothing()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        GitObjectId before = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ops.Merges.MergeAsync(context, "side", MergeMode.NoFf, cancel.Token));

        Assert.Equal(before, repo.Head);
    }

    private MergeService ServiceThatCancelsAfter(string verb)
    {
        var clients = new OpsDecoratedClients(
            ops.Context.Clients,
            async (request, run) =>
            {
                try
                {
                    return await run();
                }
                finally
                {
                    if (request.Args.Count > 0 && request.Args[0] == verb)
                    {
                        await cancel.CancelAsync();
                    }
                }
            });
        return new MergeService(clients, new MergeOperationRunner(clients, new MergeProbe(clients, ops.States)), ops.Autostash);
    }
}
