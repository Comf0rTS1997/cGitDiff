using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Merge;

public sealed class MergeServiceMergeTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Merge_fast_forwards_when_the_branch_is_ahead()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CheckoutNew("feature");
        GitObjectId tip = repo.CommitFile("b.txt", "b\n", "feature work");
        repo.Checkout("main");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.MergeAsync(context, "feature", MergeMode.Ff, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(tip, repo.Head);
    }

    [Fact]
    public async Task Merge_with_no_ff_records_a_merge_commit_even_when_a_fast_forward_was_possible()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CheckoutNew("feature");
        repo.CommitFile("b.txt", "b\n", "feature work");
        repo.Checkout("main");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.MergeAsync(context, "feature", MergeMode.NoFf, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(2, OpsScenarios.ParentCount(repo, "HEAD"));
        Assert.StartsWith("Merge branch 'feature'", repo.Git("log", "-1", "--format=%s"));
    }

    [Fact]
    public async Task Merge_of_diverged_branches_makes_a_merge_commit_without_opening_an_editor()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.MergeAsync(context, "side", MergeMode.Ff, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(2, OpsScenarios.ParentCount(repo, "HEAD"));
    }

    [Fact]
    public async Task Squash_merge_stages_the_changes_and_leaves_the_commit_to_the_user()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        GitObjectId before = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.MergeAsync(context, "side", MergeMode.Squash, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(before, repo.Head);
        Assert.Equal("side.txt", repo.Git("diff", "--cached", "--name-only"));
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Merge_with_ff_only_refuses_when_histories_diverged()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        GitObjectId before = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(() => ops.Merges.MergeAsync(context, "side", MergeMode.FfOnly, CancellationToken.None));

        Assert.Equal(before, repo.Head);
    }

    [Fact]
    public async Task Merge_of_a_branch_already_included_reports_nothing_to_do()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.Branch("old");
        repo.CommitFile("a.txt", "two\n", "second");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.MergeAsync(context, "old", MergeMode.NoFf, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.NothingToDo, outcome);
    }

    [Fact]
    public async Task Merge_with_conflicts_is_a_stopped_outcome_not_an_exception()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.MergeAsync(context, "side", MergeMode.NoFf, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Equal(RepoStateKind.Merge, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
        Assert.Equal(OpsScenarios.ConflictFile, repo.Git("diff", "--name-only", "--diff-filter=U"));
    }

    [Fact]
    public async Task Squash_merge_with_conflicts_is_stopped_even_though_git_keeps_no_merge_state()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.MergeAsync(context, "side", MergeMode.Squash, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Equal(OpsScenarios.ConflictFile, repo.Git("diff", "--name-only", "--diff-filter=U"));
    }

    [Fact]
    public async Task Merge_over_local_edits_to_the_same_file_is_refused_with_git_message()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CheckoutNew("feature");
        repo.CommitFile("a.txt", "feature\n", "feature edit");
        repo.Checkout("main");
        repo.Write("a.txt", "local edit\n");
        RepoContext context = await ops.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(() => ops.Merges.MergeAsync(context, "feature", MergeMode.Ff, CancellationToken.None));

        Assert.Contains("would be overwritten", error.Stderr);
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Continue_after_resolving_a_merge_creates_the_commit_without_an_editor()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.MergeAsync(context, "side", MergeMode.NoFf, CancellationToken.None);
        OpsScenarios.ResolveConflictedFile(repo, "both\n");

        MergeOperationOutcome outcome = await ops.Merges.ContinueAsync(context, RepoStateKind.Merge, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
        Assert.Equal(2, OpsScenarios.ParentCount(repo, "HEAD"));
    }

    [Fact]
    public async Task Continue_with_conflicts_left_is_refused_and_the_merge_stays_open()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.MergeAsync(context, "side", MergeMode.NoFf, CancellationToken.None);

        await Assert.ThrowsAsync<GitError>(() => ops.Merges.ContinueAsync(context, RepoStateKind.Merge, CancellationToken.None));

        Assert.Equal(RepoStateKind.Merge, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Abort_puts_the_branch_back_as_it_was_before_the_merge()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        GitObjectId before = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.MergeAsync(context, "side", MergeMode.NoFf, CancellationToken.None);

        await ops.Merges.AbortAsync(context, RepoStateKind.Merge, CancellationToken.None);

        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
        Assert.Equal(before, repo.Head);
        Assert.Equal("main\n", File.ReadAllText(Path.Combine(repo.Path, OpsScenarios.ConflictFile)).ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task A_merge_cannot_be_skipped()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ops.Merges.SkipAsync(context, RepoStateKind.Merge, CancellationToken.None));
    }

    [Fact]
    public async Task A_revision_that_looks_like_an_option_is_refused()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(() => ops.Merges.MergeAsync(context, "--abort", MergeMode.Ff, CancellationToken.None));
    }
}
