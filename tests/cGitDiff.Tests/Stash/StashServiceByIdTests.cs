using cGitDiff.Core.Diff;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Stash;

public sealed class StashServiceByIdTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();

    public StashServiceByIdTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("b.txt", "bee\n", "second");
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Drop_by_id_drops_the_stash_the_user_picked_even_after_another_stash_shifted_the_list()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry picked = await StashAsync(context, "a.txt", "picked change\n", "picked");
        await StashAsync(context, "b.txt", "newer change\n", "pushed by someone else meanwhile");

        await ops.Stashes.DropAsync(context, picked.Id, CancellationToken.None);

        StashEntry left = Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None));
        Assert.Equal("pushed by someone else meanwhile", left.Message);
    }

    [Fact]
    public async Task Pop_by_id_pops_the_stash_the_user_picked_even_after_another_stash_shifted_the_list()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry picked = await StashAsync(context, "a.txt", "picked change\n", "picked");
        await StashAsync(context, "b.txt", "newer change\n", "newer");

        MergeOperationOutcome outcome = await ops.Stashes.PopAsync(context, picked.Id, StashRestoreMode.WithIndex, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal("picked change\n", File.ReadAllText(Path.Combine(repo.Path, "a.txt")).ReplaceLineEndings("\n"));
        Assert.Equal("newer", Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None)).Message);
    }

    [Fact]
    public async Task Apply_by_id_applies_the_picked_stash_and_keeps_it()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry picked = await StashAsync(context, "a.txt", "picked change\n", "picked");
        await StashAsync(context, "b.txt", "newer change\n", "newer");

        MergeOperationOutcome outcome = await ops.Stashes.ApplyAsync(context, picked.Id, StashRestoreMode.WithIndex, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(" M a.txt", repo.Git("status", "--porcelain"));
        Assert.Equal(2, (await ops.Stashes.ListAsync(context, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task Branch_by_id_branches_from_the_picked_stash()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry picked = await StashAsync(context, "a.txt", "picked change\n", "picked");
        await StashAsync(context, "b.txt", "newer change\n", "newer");

        await ops.Stashes.BranchAsync(context, picked.Id, "from-picked", CancellationToken.None);

        Assert.Equal("from-picked", repo.Git("branch", "--show-current"));
        Assert.Equal(" M a.txt", repo.Git("status", "--porcelain"));
        Assert.Equal("newer", Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None)).Message);
    }

    [Fact]
    public async Task Get_files_by_id_lists_the_picked_stash_not_the_one_now_at_its_old_index()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry picked = await StashAsync(context, "a.txt", "picked change\n", "picked");
        await StashAsync(context, "b.txt", "newer change\n", "newer");

        IReadOnlyList<DiffFileChange> files = await ops.Stashes.GetFilesAsync(context, picked.Id, CancellationToken.None);

        Assert.Equal("a.txt", Assert.Single(files).Path);
    }

    [Fact]
    public async Task A_stash_that_is_gone_is_refused_by_every_write_and_the_other_stashes_stay()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry gone = await StashAsync(context, "a.txt", "picked change\n", "gone soon");
        await StashAsync(context, "b.txt", "newer change\n", "survivor");
        repo.Git("stash", "drop", "stash@{1}");

        GitError drop = await Assert.ThrowsAsync<GitError>(() => ops.Stashes.DropAsync(context, gone.Id, CancellationToken.None));
        await Assert.ThrowsAsync<GitError>(() => ops.Stashes.PopAsync(context, gone.Id, StashRestoreMode.WithIndex, CancellationToken.None));
        await Assert.ThrowsAsync<GitError>(() => ops.Stashes.ApplyAsync(context, gone.Id, StashRestoreMode.WithIndex, CancellationToken.None));
        await Assert.ThrowsAsync<GitError>(() => ops.Stashes.BranchAsync(context, gone.Id, "nope", CancellationToken.None));

        Assert.Contains("gone", drop.Message);
        Assert.Equal("survivor", Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None)).Message);
    }

    [Fact]
    public async Task Concurrent_pushes_and_id_drops_never_drop_the_wrong_stash()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry picked = await StashAsync(context, "a.txt", "picked change\n", "picked");
        repo.Write("b.txt", "bulk change\n");

        Task<bool> push = ops.Stashes.PushAsync(context, new StashPushRequest("pushed concurrently", false, false, false, []), CancellationToken.None);
        Task drop = ops.Stashes.DropAsync(context, picked.Id, CancellationToken.None);
        await Task.WhenAll(push, drop);

        StashEntry left = Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None));
        Assert.Equal("pushed concurrently", left.Message);
    }

    [Fact]
    public async Task Pop_by_id_that_conflicts_is_a_stopped_outcome_and_keeps_the_stash()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry picked = await StashAsync(context, "a.txt", "stashed\n", "conflicting");
        repo.CommitFile("a.txt", "committed later\n", "later edit");

        MergeOperationOutcome outcome = await ops.Stashes.PopAsync(context, picked.Id, StashRestoreMode.WithIndex, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Equal(picked.Id, Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None)).Id);
    }

    private async Task<StashEntry> StashAsync(RepoContext context, string file, string content, string message)
    {
        repo.Write(file, content);
        await ops.Stashes.PushAsync(context, new StashPushRequest(message, false, false, false, []), CancellationToken.None);
        return (await ops.Stashes.ListAsync(context, CancellationToken.None))[0];
    }
}
