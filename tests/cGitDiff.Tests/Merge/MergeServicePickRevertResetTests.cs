using System.Text;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Merge;

public sealed class MergeServicePickRevertResetTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Cherry_pick_copies_the_commit_onto_the_current_branch()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        GitObjectId sideTip = ParseSideTip();
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.CherryPickAsync(context, sideTip, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal("side edit", repo.Git("log", "-1", "--format=%s"));
        Assert.True(File.Exists(Path.Combine(repo.Path, "side.txt")));
    }

    [Fact]
    public async Task Cherry_pick_with_conflicts_is_a_stopped_outcome()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.CherryPickAsync(context, ParseSideTip(), CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Equal(RepoStateKind.CherryPick, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Cherry_pick_continue_commits_the_resolution()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.CherryPickAsync(context, ParseSideTip(), CancellationToken.None);
        OpsScenarios.ResolveConflictedFile(repo, "resolved\n");

        MergeOperationOutcome outcome = await ops.Merges.ContinueAsync(context, RepoStateKind.CherryPick, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal("side edit", repo.Git("log", "-1", "--format=%s"));
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Cherry_pick_skip_leaves_the_branch_untouched()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        GitObjectId before = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.CherryPickAsync(context, ParseSideTip(), CancellationToken.None);

        await ops.Merges.SkipAsync(context, RepoStateKind.CherryPick, CancellationToken.None);

        Assert.Equal(before, repo.Head);
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Cherry_pick_abort_clears_the_unfinished_operation()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        GitObjectId before = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.CherryPickAsync(context, ParseSideTip(), CancellationToken.None);

        await ops.Merges.AbortAsync(context, RepoStateKind.CherryPick, CancellationToken.None);

        Assert.Equal(before, repo.Head);
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
        Assert.Equal(string.Empty, repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Cherry_pick_of_a_merge_commit_is_refused_by_git_in_plain_words()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        repo.Merge("side", true);
        RepoContext context = await ops.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(() => ops.Merges.CherryPickAsync(context, repo.Head, CancellationToken.None));

        Assert.Contains("merge", error.Message);
    }

    [Fact]
    public async Task Revert_adds_a_commit_that_undoes_the_change()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        GitObjectId second = repo.CommitFile("b.txt", "b\n", "add b");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.RevertAsync(context, second, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.False(File.Exists(Path.Combine(repo.Path, "b.txt")));
        Assert.Equal("Revert \"add b\"", repo.Git("log", "-1", "--format=%s"));
    }

    [Fact]
    public async Task Revert_with_conflicts_stops_and_can_be_aborted()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        GitObjectId second = repo.CommitFile("a.txt", "two\n", "second edit");
        repo.CommitFile("a.txt", "three\n", "third edit");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Merges.RevertAsync(context, second, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Equal(RepoStateKind.Revert, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);

        await ops.Merges.AbortAsync(context, RepoStateKind.Revert, CancellationToken.None);
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Revert_continue_commits_the_resolution()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        GitObjectId second = repo.CommitFile("a.txt", "two\n", "second edit");
        repo.CommitFile("a.txt", "three\n", "third edit");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.RevertAsync(context, second, CancellationToken.None);
        repo.Write("a.txt", "resolved\n");
        repo.Git("add", "a.txt");

        MergeOperationOutcome outcome = await ops.Merges.ContinueAsync(context, RepoStateKind.Revert, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal("Revert \"second edit\"", repo.Git("log", "-1", "--format=%s"));
    }

    [Fact]
    public async Task Revert_skip_drops_the_revert_and_leaves_the_branch_untouched()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        GitObjectId second = repo.CommitFile("a.txt", "two\n", "second edit");
        GitObjectId third = repo.CommitFile("a.txt", "three\n", "third edit");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.RevertAsync(context, second, CancellationToken.None);

        await ops.Merges.SkipAsync(context, RepoStateKind.Revert, CancellationToken.None);

        Assert.Equal(third, repo.Head);
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Revert_of_a_merge_commit_is_refused_by_git_in_plain_words()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        repo.Merge("side", true);
        RepoContext context = await ops.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(() => ops.Merges.RevertAsync(context, repo.Head, CancellationToken.None));

        Assert.Contains("merge", error.Message);
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Soft_reset_moves_the_branch_and_keeps_the_changes_staged()
    {
        GitObjectId first = repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("a.txt", "two\n", "second");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Merges.ResetAsync(context, first.ToString(), MergeResetMode.Soft, CancellationToken.None);

        Assert.Equal(first, repo.Head);
        Assert.Equal("M  a.txt", repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Mixed_reset_moves_the_branch_and_unstages_the_changes()
    {
        GitObjectId first = repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("a.txt", "two\n", "second");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Merges.ResetAsync(context, first.ToString(), MergeResetMode.Mixed, CancellationToken.None);

        Assert.Equal(first, repo.Head);
        Assert.Equal(" M a.txt", repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Hard_reset_moves_the_branch_and_restores_the_files()
    {
        GitObjectId first = repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("a.txt", "two\n", "second");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Merges.ResetAsync(context, first.ToString(), MergeResetMode.Hard, CancellationToken.None);

        Assert.Equal(first, repo.Head);
        Assert.Equal(string.Empty, repo.Git("status", "--porcelain"));
        Assert.Equal("one\n", File.ReadAllText(Path.Combine(repo.Path, "a.txt")).ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task Reset_to_a_target_that_looks_like_an_option_is_refused()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(() => ops.Merges.ResetAsync(context, "--hard", MergeResetMode.Soft, CancellationToken.None));
    }

    [Fact]
    public async Task Abort_ends_an_unfinished_am()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CheckoutNew("side");
        repo.CommitFile("a.txt", "side\n", "side edit");
        string patch = repo.Git("format-patch", "-1", "--stdout");
        repo.Checkout("main");
        GitObjectId before = repo.CommitFile("a.txt", "main\n", "main edit");
        repo.TryGitWithInput(repo.Path, Encoding.UTF8.GetBytes(patch + "\n"), "am", "--3way");
        RepoContext context = await ops.OpenAsync(repo);
        Assert.Equal(RepoStateKind.Am, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);

        await ops.Merges.AbortAsync(context, RepoStateKind.Am, CancellationToken.None);

        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
        Assert.Equal(before, repo.Head);
    }

    private async Task<RepoContext> StopAnAmAsync()
    {
        repo.CommitFile("a.txt", "one" + Environment.NewLine, "first");
        repo.CheckoutNew("side");
        repo.CommitFile("a.txt", "side" + Environment.NewLine, "side edit");
        string patch = repo.Git("format-patch", "-1", "--stdout");
        repo.Checkout("main");
        repo.CommitFile("a.txt", "main" + Environment.NewLine, "main edit");
        repo.TryGitWithInput(repo.Path, Encoding.UTF8.GetBytes(patch + Environment.NewLine), "am", "--3way");
        RepoContext context = await ops.OpenAsync(repo);
        Assert.Equal(RepoStateKind.Am, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
        return context;
    }

    [Fact]
    public async Task Continue_after_resolving_an_am_conflict_applies_the_patch_as_a_commit()
    {
        RepoContext context = await StopAnAmAsync();
        repo.Write("a.txt", "resolved" + Environment.NewLine);
        repo.Git("add", "a.txt");

        MergeOperationOutcome outcome = await ops.Merges.ContinueAsync(context, RepoStateKind.Am, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
        Assert.Equal("side edit", repo.Git("log", "-1", "--format=%s"));
    }

    [Fact]
    public async Task Skip_in_an_am_drops_the_failing_patch_and_ends_the_session()
    {
        RepoContext context = await StopAnAmAsync();
        string before = repo.Git("rev-parse", "HEAD");

        await ops.Merges.SkipAsync(context, RepoStateKind.Am, CancellationToken.None);

        Assert.Equal(RepoStateKind.None, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
        Assert.Equal(before, repo.Git("rev-parse", "HEAD"));
    }

    private GitObjectId ParseSideTip()
    {
        return GitObjectId.Parse(repo.Git("rev-parse", "side"));
    }
}
