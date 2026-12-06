using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Stash;

public sealed class StashAutostashKeptTests : IDisposable
{
    private const string MarkerFile = "cgitdiff-autostash";

    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();

    public StashAutostashKeptTests()
    {
        repo.CommitFile("b.txt", "bee\n", "bee");
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task A_kept_autostash_is_popped_when_the_merge_is_continued()
    {
        RepoContext context = await StopMergeWithLocalEditAsync();
        OpsScenarios.ResolveConflictedFile(repo, "both\n");

        MergeOperationOutcome outcome = await ops.Merges.ContinueAsync(context, RepoStateKind.Merge, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(" M b.txt", repo.Git("status", "--porcelain"));
        Assert.Empty(await ops.Stashes.ListAsync(context, CancellationToken.None));
        Assert.False(File.Exists(MarkerPath(context)));
    }

    [Fact]
    public async Task A_kept_autostash_is_popped_when_the_merge_is_aborted()
    {
        RepoContext context = await StopMergeWithLocalEditAsync();

        await ops.Merges.AbortAsync(context, RepoStateKind.Merge, CancellationToken.None);

        Assert.Equal(" M b.txt", repo.Git("status", "--porcelain"));
        Assert.Empty(await ops.Stashes.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_kept_autostash_is_popped_when_the_conflicting_rebase_step_is_skipped()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        repo.Checkout("side");
        repo.Write("b.txt", "local edit\n");
        RepoContext context = await ops.OpenAsync(repo);
        StashAutostashOutcome kept = await ops.Autostash.StashAroundAsync(context, () => ops.Merges.RebaseAsync(context, "main", CancellationToken.None), CancellationToken.None);
        Assert.Equal(StashAutostashOutcome.KeptForUnfinishedOperation, kept);

        MergeOperationOutcome outcome = await ops.Merges.SkipAsync(context, RepoStateKind.Rebase, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(" M b.txt", repo.Git("status", "--porcelain"));
        Assert.Empty(await ops.Stashes.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task The_stash_stays_while_a_continue_stops_again_and_comes_back_when_the_operation_is_finally_aborted()
    {
        repo.CommitFile(OpsScenarios.ConflictFile, "base\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile(OpsScenarios.ConflictFile, "side one\n", "side one");
        repo.CommitFile(OpsScenarios.ConflictFile, "side two\n", "side two");
        repo.Checkout("main");
        repo.CommitFile(OpsScenarios.ConflictFile, "main\n", "main edit");
        repo.Checkout("side");
        repo.Write("b.txt", "local edit\n");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Autostash.StashAroundAsync(context, () => ops.Merges.RebaseAsync(context, "main", CancellationToken.None), CancellationToken.None);
        OpsScenarios.ResolveConflictedFile(repo, "resolved one\n");

        MergeOperationOutcome outcome = await ops.Merges.ContinueAsync(context, RepoStateKind.Rebase, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None));
        Assert.True(File.Exists(MarkerPath(context)));

        await ops.Merges.AbortAsync(context, RepoStateKind.Rebase, CancellationToken.None);
        Assert.Equal(" M b.txt", repo.Git("status", "--porcelain"));
        Assert.Empty(await ops.Stashes.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_pop_that_conflicts_after_the_continue_is_reported_and_the_stash_stays()
    {
        repo.CommitFile("a.txt", "one\n", "a one");
        OpsScenarios.DivergeOnOneFile(repo, "side");
        repo.Checkout("side");
        repo.CommitFile("a.txt", "side a\n", "side a");
        repo.Checkout("main");
        repo.Write("a.txt", "local a\n");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Autostash.StashAroundAsync(context, () => ops.Merges.MergeAsync(context, "side", MergeMode.NoFf, CancellationToken.None), CancellationToken.None);
        OpsScenarios.ResolveConflictedFile(repo, "both\n");

        GitError error = await Assert.ThrowsAsync<GitError>(() => ops.Merges.ContinueAsync(context, RepoStateKind.Merge, CancellationToken.None));

        Assert.Contains("conflicts", error.Message);
        Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_kept_stash_that_was_dropped_by_hand_is_not_an_error_when_the_operation_ends()
    {
        RepoContext context = await StopMergeWithLocalEditAsync();
        repo.Git("stash", "drop");
        OpsScenarios.ResolveConflictedFile(repo, "both\n");

        MergeOperationOutcome outcome = await ops.Merges.ContinueAsync(context, RepoStateKind.Merge, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
    }

    [Fact]
    public async Task Restoring_with_nothing_kept_does_nothing()
    {
        RepoContext context = await ops.OpenAsync(repo);

        StashAutostashOutcome outcome = await ops.Autostash.RestoreKeptAsync(context);

        Assert.Equal(StashAutostashOutcome.NothingToStash, outcome);
    }

    [Fact]
    public async Task Restoring_while_the_operation_is_still_unfinished_leaves_the_stash_alone()
    {
        RepoContext context = await StopMergeWithLocalEditAsync();

        StashAutostashOutcome outcome = await ops.Autostash.RestoreKeptAsync(context);

        Assert.Equal(StashAutostashOutcome.KeptForUnfinishedOperation, outcome);
        Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_marker_left_behind_by_an_operation_finished_outside_the_app_is_forgotten_by_the_next_autostash()
    {
        RepoContext context = await StopMergeWithLocalEditAsync();
        repo.Git("merge", "--abort");
        repo.Git("stash", "pop");
        Assert.True(File.Exists(MarkerPath(context)));
        repo.Write("b.txt", "another edit\n");

        await ops.Autostash.StashAroundAsync(context, () => Task.CompletedTask, CancellationToken.None);

        Assert.False(File.Exists(MarkerPath(context)));
    }

    private async Task<RepoContext> StopMergeWithLocalEditAsync()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        repo.Write("b.txt", "local edit\n");
        RepoContext context = await ops.OpenAsync(repo);
        StashAutostashOutcome kept = await ops.Autostash.StashAroundAsync(
            context,
            () => ops.Merges.MergeAsync(context, "side", MergeMode.NoFf, CancellationToken.None),
            CancellationToken.None);
        Assert.Equal(StashAutostashOutcome.KeptForUnfinishedOperation, kept);
        Assert.True(File.Exists(MarkerPath(context)));
        return context;
    }

    private static string MarkerPath(RepoContext context)
    {
        return Path.Combine(context.GitDir, MarkerFile);
    }
}
