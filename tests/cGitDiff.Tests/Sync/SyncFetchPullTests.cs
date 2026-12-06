using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Sync;

public sealed class SyncFetchPullTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo origin = TempRepo.InitBare();
    private readonly TempRepo repo = TempRepo.Init();

    public SyncFetchPullTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.AddRemote("origin", origin);
        repo.Git("push", "-u", "origin", "main");
    }

    public void Dispose()
    {
        repo.Dispose();
        origin.Dispose();
    }

    [Fact]
    public async Task Fetch_all_brings_in_commits_pushed_by_someone_else()
    {
        using TempRepo other = TempRepo.CloneOf(origin);
        GitObjectId theirs = other.CommitFile("b.txt", "b\n", "theirs");
        other.Git("push", "origin", "main");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Sync.FetchAsync(context, new SyncFetchRequest(null, false), null, CancellationToken.None);

        Assert.Equal(theirs.ToString(), repo.Git("rev-parse", "origin/main"));
    }

    [Fact]
    public async Task Fetch_of_one_remote_leaves_the_other_remotes_alone()
    {
        using TempRepo second = TempRepo.InitBare();
        repo.AddRemote("second", second);
        repo.Git("push", "second", "main");
        GitObjectId known = repo.Head;
        using TempRepo other = TempRepo.CloneOf(second);
        GitObjectId advanced = other.CommitFile("c.txt", "c\n", "on second");
        other.Git("push", "origin", "main");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Sync.FetchAsync(context, new SyncFetchRequest("origin", false), null, CancellationToken.None);
        Assert.Equal(known.ToString(), repo.Git("rev-parse", "second/main"));

        await ops.Sync.FetchAsync(context, new SyncFetchRequest(null, false), null, CancellationToken.None);
        Assert.Equal(advanced.ToString(), repo.Git("rev-parse", "second/main"));
    }

    [Fact]
    public async Task Fetch_with_prune_drops_tracking_branches_deleted_on_the_remote()
    {
        repo.Git("push", "origin", "main:refs/heads/gone");
        repo.Git("fetch", "origin");
        origin.Git("branch", "-D", "gone");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Sync.FetchAsync(context, new SyncFetchRequest("origin", false), null, CancellationToken.None);
        Assert.Contains("origin/gone", repo.Git("branch", "--remotes"));

        await ops.Sync.FetchAsync(context, new SyncFetchRequest("origin", true), null, CancellationToken.None);
        Assert.DoesNotContain("origin/gone", repo.Git("branch", "--remotes"));
    }

    [Fact]
    public async Task Fetch_all_with_prune_drops_tracking_branches_deleted_on_the_remote()
    {
        repo.Git("push", "origin", "main:refs/heads/gone");
        repo.Git("fetch", "origin");
        origin.Git("branch", "-D", "gone");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Sync.FetchAsync(context, new SyncFetchRequest(null, true), null, CancellationToken.None);

        Assert.DoesNotContain("origin/gone", repo.Git("branch", "--remotes"));
    }

    [Fact]
    public async Task Fetch_reports_progress_when_there_are_objects_to_receive()
    {
        using TempRepo other = TempRepo.CloneOf(origin);
        other.CommitFile("b.txt", "b\n", "theirs");
        other.Git("push", "origin", "main");
        RepoContext context = await ops.OpenAsync(repo);
        var progress = new OpsRecordingProgress();

        await ops.Sync.FetchAsync(context, new SyncFetchRequest("origin", false), progress, CancellationToken.None);

        Assert.NotEmpty(progress.Reports);
    }

    [Fact]
    public async Task Fetch_can_be_cancelled()
    {
        RepoContext context = await ops.OpenAsync(repo);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ops.Sync.FetchAsync(context, new SyncFetchRequest(null, false), null, cancelled.Token));
    }

    [Fact]
    public async Task Fetch_of_one_branch_updates_only_its_tracking_branch()
    {
        repo.Git("push", "origin", "main:refs/heads/topic");
        repo.Git("fetch", "origin");
        GitObjectId known = repo.Head;
        using TempRepo other = TempRepo.CloneOf(origin);
        GitObjectId theirs = other.CommitFile("b.txt", "b\n", "theirs");
        other.Git("push", "origin", "main", "main:topic");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Sync.FetchAsync(context, new SyncFetchRequest("origin", false) { Branch = "topic" }, null, CancellationToken.None);

        Assert.Equal(theirs.ToString(), repo.Git("rev-parse", "origin/topic"));
        Assert.Equal(known.ToString(), repo.Git("rev-parse", "origin/main"));
    }

    [Fact]
    public async Task Fetch_of_one_branch_does_not_prune_the_others()
    {
        repo.Git("push", "origin", "main:refs/heads/topic", "main:refs/heads/gone");
        repo.Git("fetch", "origin");
        origin.Git("branch", "-D", "gone");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Sync.FetchAsync(context, new SyncFetchRequest("origin", true) { Branch = "topic" }, null, CancellationToken.None);

        Assert.Contains("origin/gone", repo.Git("branch", "--remotes"));
    }

    [Fact]
    public async Task Fetch_of_a_branch_that_is_not_on_the_remote_fails()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(
            () => ops.Sync.FetchAsync(context, new SyncFetchRequest("origin", false) { Branch = "missing" }, null, CancellationToken.None));
    }

    [Fact]
    public async Task Fetch_of_one_branch_needs_its_remote()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<ArgumentException>(
            () => ops.Sync.FetchAsync(context, new SyncFetchRequest(null, false) { Branch = "main" }, null, CancellationToken.None));
    }

    [Fact]
    public async Task Fetch_of_a_branch_named_like_an_option_is_refused()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(
            () => ops.Sync.FetchAsync(context, new SyncFetchRequest("origin", false) { Branch = "--upload-pack=x" }, null, CancellationToken.None));
    }

    [Fact]
    public async Task Pull_fast_forwards_to_the_remote_commit()
    {
        using TempRepo other = TempRepo.CloneOf(origin);
        GitObjectId theirs = other.CommitFile("b.txt", "b\n", "theirs");
        other.Git("push", "origin", "main");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, false), null, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(theirs, repo.Head);
    }

    [Fact]
    public async Task Pull_when_already_current_does_nothing()
    {
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Merge, false), null, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.NothingToDo, outcome);
    }

    [Fact]
    public async Task Pull_in_merge_mode_joins_diverged_histories_with_a_merge_commit()
    {
        using TempRepo other = TempRepo.CloneOf(origin);
        other.CommitFile("b.txt", "b\n", "theirs");
        other.Git("push", "origin", "main");
        repo.CommitFile("c.txt", "c\n", "mine");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Merge, false), null, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(2, OpsScenarios.ParentCount(repo, "HEAD"));
    }

    [Fact]
    public async Task Pull_with_conflicting_edits_stops_in_a_merge()
    {
        using TempRepo other = TempRepo.CloneOf(origin);
        other.CommitFile("a.txt", "theirs\n", "their edit");
        other.Git("push", "origin", "main");
        repo.CommitFile("a.txt", "mine\n", "my edit");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Merge, false), null, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Equal(RepoStateKind.Merge, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Pull_ff_only_refuses_when_histories_diverged()
    {
        using TempRepo other = TempRepo.CloneOf(origin);
        other.CommitFile("b.txt", "b\n", "theirs");
        other.Git("push", "origin", "main");
        GitObjectId mine = repo.CommitFile("c.txt", "c\n", "mine");
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(() => ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, false), null, CancellationToken.None));

        Assert.Equal(mine, repo.Head);
    }

    [Fact]
    public async Task Pull_with_rebase_replays_local_commits_on_top()
    {
        using TempRepo other = TempRepo.CloneOf(origin);
        GitObjectId theirs = other.CommitFile("b.txt", "b\n", "theirs");
        other.Git("push", "origin", "main");
        repo.CommitFile("c.txt", "c\n", "mine");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Rebase, false), null, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(theirs.ToString(), repo.Git("rev-parse", "HEAD~1"));
    }

    [Fact]
    public async Task Pull_with_rebase_and_conflicts_stops_in_a_rebase()
    {
        using TempRepo other = TempRepo.CloneOf(origin);
        other.CommitFile("a.txt", "theirs\n", "their edit");
        other.Git("push", "origin", "main");
        repo.CommitFile("a.txt", "mine\n", "my edit");
        RepoContext context = await ops.OpenAsync(repo);

        MergeOperationOutcome outcome = await ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Rebase, false), null, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Equal(RepoStateKind.Rebase, (await ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Pull_with_prune_also_drops_deleted_remote_branches()
    {
        repo.Git("push", "origin", "main:refs/heads/gone");
        repo.Git("fetch", "origin");
        origin.Git("branch", "-D", "gone");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, true), null, CancellationToken.None);

        Assert.DoesNotContain("origin/gone", repo.Git("branch", "--remotes"));
    }
}
