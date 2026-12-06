using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Undo;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Undo;

public sealed class UndoServiceTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Undoing_a_commit_moves_the_branch_back_and_keeps_the_changes_staged()
    {
        GitObjectId first = repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("a.txt", "two\n", "second");
        RepoContext context = await ops.OpenAsync(repo);

        UndoPlan plan = await PlanAsync(context);

        Assert.Equal(UndoKind.Commit, plan.Kind);
        Assert.Equal(["reset", "--soft", first.ToString()], Assert.Single(plan.Steps).Args);
        Assert.Equal($"git reset --soft {first}", Assert.Single(plan.Steps).CommandLine);
        Assert.Contains("commit: second", plan.Description);
        Assert.Contains("main", plan.Description);
        Assert.False(plan.DiscardsChanges);

        await ops.Undo.UndoAsync(context, plan, CancellationToken.None);

        Assert.Equal(first, repo.Head);
        Assert.Equal("M  a.txt", repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Undoing_a_commit_made_on_a_detached_head_names_head_not_a_branch()
    {
        GitObjectId first = repo.CommitFile("a.txt", "one\n", "first");
        repo.CheckoutDetached("HEAD");
        repo.CommitFile("a.txt", "two\n", "second");
        RepoContext context = await ops.OpenAsync(repo);

        UndoPlan plan = await PlanAsync(context);
        await ops.Undo.UndoAsync(context, plan, CancellationToken.None);

        Assert.StartsWith("Move HEAD back", plan.Description);
        Assert.Equal(first, repo.Head);
    }

    [Fact]
    public async Task Undoing_an_amend_restores_the_commit_that_was_amended()
    {
        GitObjectId original = repo.CommitFile("a.txt", "one\n", "first");
        repo.Write("a.txt", "amended\n");
        repo.Git("commit", "-a", "--amend", "--no-edit");
        RepoContext context = await ops.OpenAsync(repo);

        UndoPlan plan = await PlanAsync(context);
        await ops.Undo.UndoAsync(context, plan, CancellationToken.None);

        Assert.Equal(UndoKind.Amend, plan.Kind);
        Assert.Equal(original, repo.Head);
        Assert.Equal("M  a.txt", repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Undoing_a_hard_reset_brings_the_commits_and_files_back()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        GitObjectId second = repo.CommitFile("a.txt", "two\n", "second");
        repo.Git("reset", "--hard", "HEAD~1");
        RepoContext context = await ops.OpenAsync(repo);

        UndoPlan plan = await PlanAsync(context);
        await ops.Undo.UndoAsync(context, plan, CancellationToken.None);

        Assert.Equal(UndoKind.Reset, plan.Kind);
        Assert.Equal(["reset", "--keep", second.ToString()], plan.Steps[0].Args);
        Assert.Equal(second, repo.Head);
        Assert.Equal("two\n", File.ReadAllText(Path.Combine(repo.Path, "a.txt")).ReplaceLineEndings("\n"));
        Assert.Equal(string.Empty, repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Undoing_a_soft_reset_keeps_the_staged_state_it_left()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        GitObjectId second = repo.CommitFile("a.txt", "two\n", "second");
        repo.Git("reset", "--soft", "HEAD~1");
        RepoContext context = await ops.OpenAsync(repo);

        UndoPlan plan = await PlanAsync(context);
        await ops.Undo.UndoAsync(context, plan, CancellationToken.None);

        Assert.Equal(["reset", "--soft", second.ToString()], plan.Steps[0].Args);
        Assert.Equal(second, repo.Head);
        Assert.Equal(string.Empty, repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Undoing_a_mixed_reset_keeps_the_files_as_they_are()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        GitObjectId second = repo.CommitFile("a.txt", "two\n", "second");
        repo.Git("reset", "HEAD~1");
        RepoContext context = await ops.OpenAsync(repo);

        UndoPlan plan = await PlanAsync(context);
        await ops.Undo.UndoAsync(context, plan, CancellationToken.None);

        Assert.Equal(["reset", "--mixed", second.ToString()], plan.Steps[0].Args);
        Assert.Equal(second, repo.Head);
        Assert.Equal(string.Empty, repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task A_reset_with_new_edits_on_top_is_refused_rather_than_guessed()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("a.txt", "two\n", "second");
        repo.Git("reset", "--hard", "HEAD~1");
        repo.Write("a.txt", "new edit after the reset\n");
        RepoContext context = await ops.OpenAsync(repo);

        Assert.Null(await ops.Undo.GetPlanAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_reset_that_moved_nothing_is_skipped_to_find_the_real_last_operation()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("a.txt", "two\n", "second");
        repo.Git("reset");
        RepoContext context = await ops.OpenAsync(repo);

        UndoPlan plan = await PlanAsync(context);

        Assert.Equal(UndoKind.Commit, plan.Kind);
    }

    [Fact]
    public async Task Undoing_a_merge_commit_returns_to_the_tip_before_the_merge()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        GitObjectId before = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.MergeAsync(context, "side", MergeMode.NoFf, CancellationToken.None);

        UndoPlan plan = await PlanAsync(context);
        await ops.Undo.UndoAsync(context, plan, CancellationToken.None);

        Assert.Equal(UndoKind.Merge, plan.Kind);
        Assert.Equal(before, repo.Head);
        Assert.False(File.Exists(Path.Combine(repo.Path, "side.txt")));
    }

    [Fact]
    public async Task Undoing_a_fast_forward_merge_returns_to_the_old_tip()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CheckoutNew("feature");
        repo.CommitFile("b.txt", "b\n", "feature work");
        repo.Checkout("main");
        GitObjectId before = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.MergeAsync(context, "feature", MergeMode.Ff, CancellationToken.None);

        UndoPlan plan = await PlanAsync(context);
        await ops.Undo.UndoAsync(context, plan, CancellationToken.None);

        Assert.Equal(UndoKind.Merge, plan.Kind);
        Assert.Equal(before, repo.Head);
    }

    [Fact]
    public async Task Undoing_a_merge_does_not_touch_unrelated_local_edits()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.MergeAsync(context, "side", MergeMode.NoFf, CancellationToken.None);
        repo.Write("base.txt", "my unrelated edit\n");

        UndoPlan plan = await PlanAsync(context);
        await ops.Undo.UndoAsync(context, plan, CancellationToken.None);

        Assert.Equal("my unrelated edit\n", File.ReadAllText(Path.Combine(repo.Path, "base.txt")).ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task Undoing_a_rebase_restores_the_original_commits_of_the_branch()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        repo.Checkout("side");
        GitObjectId original = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);

        UndoPlan plan = await PlanAsync(context);
        await ops.Undo.UndoAsync(context, plan, CancellationToken.None);

        Assert.Equal(UndoKind.Rebase, plan.Kind);
        Assert.Equal(["reset", "--keep", original.ToString()], plan.Steps[0].Args);
        Assert.Equal(original, repo.Head);
        Assert.Equal("side", repo.Git("branch", "--show-current"));
    }

    [Fact]
    public async Task Undoing_a_cherry_pick_removes_the_picked_commit_and_its_changes()
    {
        OpsScenarios.DivergeCleanly(repo, "side");
        GitObjectId before = repo.Head;
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.CherryPickAsync(context, GitObjectId.Parse(repo.Git("rev-parse", "side")), CancellationToken.None);

        UndoPlan plan = await PlanAsync(context);
        await ops.Undo.UndoAsync(context, plan, CancellationToken.None);

        Assert.Equal(before, repo.Head);
        Assert.False(File.Exists(Path.Combine(repo.Path, "side.txt")));
    }

    [Fact]
    public async Task Undoing_a_branch_delete_recreates_the_branch_at_its_old_tip()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CheckoutNew("feature");
        GitObjectId tip = repo.CommitFile("b.txt", "b\n", "feature work");
        repo.Checkout("main");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Branches.DeleteAsync(context, "feature", true, CancellationToken.None);

        UndoPlan plan = await PlanAsync(context);
        await ops.Undo.UndoAsync(context, plan, CancellationToken.None);

        Assert.Equal(UndoKind.BranchDelete, plan.Kind);
        Assert.Equal(["branch", "feature", tip.ToString()], plan.Steps[0].Args);
        Assert.Contains("feature", plan.Description);
        Assert.Equal(tip.ToString(), repo.Git("rev-parse", "feature"));
    }

    [Fact]
    public async Task After_the_delete_is_undone_the_next_plan_is_about_something_else()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.Branch("feature");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Branches.DeleteAsync(context, "feature", false, CancellationToken.None);
        await ops.Undo.UndoAsync(context, await PlanAsync(context), CancellationToken.None);

        UndoPlan? next = await ops.Undo.GetPlanAsync(context, CancellationToken.None);

        Assert.NotEqual(UndoKind.BranchDelete, next?.Kind);
    }

    [Fact]
    public async Task A_write_after_the_delete_means_the_delete_is_no_longer_the_last_operation()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.Branch("feature");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Branches.DeleteAsync(context, "feature", false, CancellationToken.None);
        await ops.Tags.CreateLightweightAsync(context, "v1", "HEAD", CancellationToken.None);

        UndoPlan? plan = await ops.Undo.GetPlanAsync(context, CancellationToken.None);

        Assert.NotEqual(UndoKind.BranchDelete, plan?.Kind);
    }

    [Fact]
    public async Task A_repository_without_commits_has_nothing_to_undo()
    {
        RepoContext context = await ops.OpenAsync(repo);

        Assert.Null(await ops.Undo.GetPlanAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task The_very_first_commit_cannot_be_undone()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        RepoContext context = await ops.OpenAsync(repo);

        Assert.Null(await ops.Undo.GetPlanAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_checkout_as_the_last_operation_is_not_undone_and_hides_older_commits()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("a.txt", "two\n", "second");
        repo.Branch("other");
        repo.Checkout("other");
        RepoContext context = await ops.OpenAsync(repo);

        Assert.Null(await ops.Undo.GetPlanAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task While_a_merge_is_unfinished_nothing_is_offered()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Merges.MergeAsync(context, "side", MergeMode.NoFf, CancellationToken.None);

        Assert.Null(await ops.Undo.GetPlanAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_plan_that_went_stale_is_refused_and_changes_nothing()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("a.txt", "two\n", "second");
        RepoContext context = await ops.OpenAsync(repo);
        UndoPlan plan = await PlanAsync(context);
        GitObjectId newer = repo.CommitFile("a.txt", "three\n", "third");

        await Assert.ThrowsAsync<GitError>(() => ops.Undo.UndoAsync(context, plan, CancellationToken.None));

        Assert.Equal(newer, repo.Head);
    }

    [Fact]
    public async Task A_plan_that_was_not_made_by_the_service_never_runs()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("a.txt", "two\n", "second");
        repo.Write("keep.txt", "untracked and precious\n");
        RepoContext context = await ops.OpenAsync(repo);
        var forged = new UndoPlan(UndoKind.Commit, "Tidy up", [new UndoStep(["clean", "-fdx"])], false);

        await Assert.ThrowsAsync<GitError>(() => ops.Undo.UndoAsync(context, forged, CancellationToken.None));

        Assert.True(File.Exists(Path.Combine(repo.Path, "keep.txt")));
    }

    private async Task<UndoPlan> PlanAsync(RepoContext context)
    {
        UndoPlan? plan = await ops.Undo.GetPlanAsync(context, CancellationToken.None);
        Assert.NotNull(plan);
        return plan;
    }
}
