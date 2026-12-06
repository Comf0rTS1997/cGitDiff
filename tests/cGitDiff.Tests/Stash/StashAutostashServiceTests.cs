using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Stash;

public sealed class StashAutostashServiceTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();

    public StashAutostashServiceTests()
    {
        repo.CommitFile("a.txt", "line1\nline2\nline3\n", "first");
        repo.CommitFile("b.txt", "bee\n", "second");
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task The_action_runs_on_a_clean_tree_and_the_changes_come_back_afterwards()
    {
        repo.Write("a.txt", "line1 edited\nline2\nline3\n");
        repo.Write("untracked.txt", "fresh\n");
        RepoContext context = await ops.OpenAsync(repo);
        string statusDuring = string.Empty;

        await ops.Autostash.StashAroundAsync(
            context,
            () =>
            {
                statusDuring = repo.Git("status", "--porcelain");
                return Task.CompletedTask;
            },
            CancellationToken.None);

        Assert.Equal(string.Empty, statusDuring);
        Assert.Equal(" M a.txt\n?? untracked.txt", repo.Git("status", "--porcelain").ReplaceLineEndings("\n"));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task A_checkout_that_git_refuses_for_local_changes_works_inside_the_autostash()
    {
        repo.CheckoutNew("feature");
        repo.CommitFile("a.txt", "line1\nline2\nline3 on feature\n", "feature edit");
        repo.Checkout("main");
        repo.Write("a.txt", "line1 local\nline2\nline3\n");
        RepoContext context = await ops.OpenAsync(repo);
        await Assert.ThrowsAsync<GitError>(() => ops.Branches.CheckoutAsync(context, "feature", CancellationToken.None));

        await ops.Autostash.StashAroundAsync(context, () => ops.Branches.CheckoutAsync(context, "feature", CancellationToken.None), CancellationToken.None);

        Assert.Equal("feature", repo.Git("branch", "--show-current"));
        Assert.Equal("line1 local\nline2\nline3 on feature\n", File.ReadAllText(Path.Combine(repo.Path, "a.txt")).ReplaceLineEndings("\n"));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task With_nothing_to_stash_the_action_just_runs()
    {
        RepoContext context = await ops.OpenAsync(repo);
        bool ran = false;

        await ops.Autostash.StashAroundAsync(
            context,
            () =>
            {
                ran = true;
                return Task.CompletedTask;
            },
            CancellationToken.None);

        Assert.True(ran);
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task A_failing_action_still_gets_the_changes_back_and_its_error_is_rethrown()
    {
        repo.Write("a.txt", "line1 edited\nline2\nline3\n");
        RepoContext context = await ops.OpenAsync(repo);
        var failure = new GitError(["pull"], 1, "error: boom");

        GitError thrown = await Assert.ThrowsAsync<GitError>(() => ops.Autostash.StashAroundAsync(context, () => throw failure, CancellationToken.None));

        Assert.Same(failure, thrown);
        Assert.Equal(" M a.txt", repo.Git("status", "--porcelain"));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task A_failure_that_is_not_a_git_error_also_restores_the_changes()
    {
        repo.Write("a.txt", "line1 edited\nline2\nline3\n");
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ops.Autostash.StashAroundAsync(context, () => throw new InvalidOperationException("nope"), CancellationToken.None));

        Assert.Equal(" M a.txt", repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task A_pop_that_conflicts_keeps_the_stash_and_says_so()
    {
        repo.Write("a.txt", "local edit\n");
        RepoContext context = await ops.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(
            () => ops.Autostash.StashAroundAsync(context, () => Task.Run(() => repo.CommitFile("a.txt", "committed meanwhile\n", "meanwhile")), CancellationToken.None));

        Assert.Contains("conflicts", error.Message);
        Assert.Contains("stash list", error.Message);
        Assert.Single(repo.Git("stash", "list").Split('\n'));
    }

    [Fact]
    public async Task An_action_that_stops_in_the_middle_of_an_operation_is_reported_as_stopped_not_failed()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        repo.Write("b.txt", "local edit\n");
        RepoContext context = await ops.OpenAsync(repo);

        StashAutostashOutcome outcome = await ops.Autostash.StashAroundAsync(
            context,
            () => ops.Merges.MergeAsync(context, "side", Core.Merge.MergeMode.NoFf, CancellationToken.None),
            CancellationToken.None);

        Assert.Equal(StashAutostashOutcome.KeptForUnfinishedOperation, outcome);
        Assert.Single(repo.Git("stash", "list").Split('\n'));
        Assert.Equal(RepoStateKind.Merge, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task The_outcome_says_whether_anything_was_stashed_and_restored()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashAutostashOutcome clean = await ops.Autostash.StashAroundAsync(context, () => Task.CompletedTask, CancellationToken.None);
        repo.Write("a.txt", "line1 edited\nline2\nline3\n");

        StashAutostashOutcome dirty = await ops.Autostash.StashAroundAsync(context, () => Task.CompletedTask, CancellationToken.None);

        Assert.Equal(StashAutostashOutcome.NothingToStash, clean);
        Assert.Equal(StashAutostashOutcome.Restored, dirty);
    }

    [Fact]
    public async Task A_stash_that_something_else_removed_before_the_restore_is_reported_not_ignored()
    {
        repo.Write("a.txt", "line1 edited\nline2\nline3\n");
        RepoContext context = await ops.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(
            () => ops.Autostash.StashAroundAsync(context, () => Task.Run(() => repo.Git("stash", "drop")), CancellationToken.None));

        Assert.Contains("not put back", error.Message);
        Assert.Contains("gone", error.Message);
    }

    [Fact]
    public async Task A_cancel_that_arrives_right_after_the_stash_was_made_still_restores_the_changes()
    {
        repo.Write("a.txt", "line1 edited\nline2\nline3\n");
        using var source = new CancellationTokenSource();
        var clients = new OpsDecoratedClients(
            ops.Context.Clients,
            async (request, run) =>
            {
                GitResult result = await run();

                if (request.Args.Count > 1 && request.Args[0] == "stash" && request.Args[1] == "push")
                {
                    await source.CancelAsync();
                }

                return result;
            });
        var stash = new StashService(clients, new MergeOperationRunner(clients, new MergeProbe(clients, ops.States)));
        var autostash = new StashAutostashService(stash, ops.States);
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => autostash.StashAroundAsync(
                context,
                () =>
                {
                    source.Token.ThrowIfCancellationRequested();
                    return Task.CompletedTask;
                },
                source.Token));

        Assert.Equal(" M a.txt", repo.Git("status", "--porcelain"));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task A_token_that_is_already_cancelled_stops_before_anything_is_stashed()
    {
        repo.Write("a.txt", "line1 edited\nline2\nline3\n");
        RepoContext context = await ops.OpenAsync(repo);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ops.Autostash.StashAroundAsync(context, () => Task.CompletedTask, source.Token));

        Assert.Equal(" M a.txt", repo.Git("status", "--porcelain"));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task A_cancelled_action_still_restores_the_changes()
    {
        repo.Write("a.txt", "line1 edited\nline2\nline3\n");
        RepoContext context = await ops.OpenAsync(repo);
        using var source = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ops.Autostash.StashAroundAsync(
                context,
                async () =>
                {
                    await source.CancelAsync();
                    source.Token.ThrowIfCancellationRequested();
                },
                source.Token));

        Assert.Equal(" M a.txt", repo.Git("status", "--porcelain"));
    }
}
