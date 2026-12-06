using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Stash;

public sealed class StashServiceIndexTests : IDisposable
{
    private const string Base = "a\nb\nc\nd\ne\n";

    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();

    public StashServiceIndexTests()
    {
        repo.CommitFile("a.txt", Base, "first");
        repo.CommitFile("b.txt", "bee\n", "second");
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Pop_puts_back_what_was_staged_as_staged()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry stash = await StashStagedAndUnstagedAsync(context);

        MergeOperationOutcome outcome = await ops.Stashes.PopAsync(context, stash.Id, StashRestoreMode.WithIndex, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal("M  a.txt\n M b.txt", repo.Git("status", "--porcelain").ReplaceLineEndings("\n"));
        Assert.Empty(await ops.Stashes.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task Apply_puts_back_what_was_staged_as_staged_and_keeps_the_stash()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry stash = await StashStagedAndUnstagedAsync(context);

        MergeOperationOutcome outcome = await ops.Stashes.ApplyAsync(context, stash.Id, StashRestoreMode.WithIndex, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal("M  a.txt\n M b.txt", repo.Git("status", "--porcelain").ReplaceLineEndings("\n"));
        Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_refused_index_is_reported_and_leaves_the_stash_and_the_repository_untouched()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry stash = await StashStagedAndUnstagedAsync(context);
        StageOtherLineOfTheSameFile();

        GitError error = await Assert.ThrowsAsync<GitError>(() => ops.Stashes.PopAsync(context, stash.Id, StashRestoreMode.WithIndex, CancellationToken.None));

        Assert.True(StashApplyFailure.IsIndexRefused(error));
        Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None));
        Assert.Equal("M  a.txt", repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Popping_without_the_index_after_a_refusal_merges_the_changes_in_and_drops_the_stash()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry stash = await StashStagedAndUnstagedAsync(context);
        StageOtherLineOfTheSameFile();

        MergeOperationOutcome outcome = await ops.Stashes.PopAsync(context, stash.Id, StashRestoreMode.WithoutIndex, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal("a\nb2\nc\nd4\ne\n", File.ReadAllText(Path.Combine(repo.Path, "a.txt")).ReplaceLineEndings("\n"));
        Assert.Equal("MM a.txt\n M b.txt", repo.Git("status", "--porcelain").ReplaceLineEndings("\n"));
        Assert.Empty(await ops.Stashes.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task Applying_without_the_index_keeps_the_stash_and_leaves_what_it_staged_unstaged()
    {
        RepoContext context = await ops.OpenAsync(repo);
        StashEntry stash = await StashStagedAndUnstagedAsync(context);

        await ops.Stashes.ApplyAsync(context, stash.Id, StashRestoreMode.WithoutIndex, CancellationToken.None);

        Assert.Equal(" M a.txt\n M b.txt", repo.Git("status", "--porcelain").ReplaceLineEndings("\n"));
        Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public void Only_the_index_refusal_is_recognized_as_one()
    {
        var other = new GitError(["stash", "apply"], 1, "error: Your local changes would be overwritten.");

        Assert.False(StashApplyFailure.IsIndexRefused(other));
    }

    private async Task<StashEntry> StashStagedAndUnstagedAsync(RepoContext context)
    {
        repo.Write("a.txt", "a\nb2\nc\nd\ne\n");
        repo.Git("add", "a.txt");
        repo.Write("b.txt", "bee changed\n");
        await ops.Stashes.PushAsync(context, new StashPushRequest("mixed", false, false, false, []), CancellationToken.None);
        return (await ops.Stashes.ListAsync(context, CancellationToken.None))[0];
    }

    private void StageOtherLineOfTheSameFile()
    {
        repo.Write("a.txt", "a\nb\nc\nd4\ne\n");
        repo.Git("add", "a.txt");
    }
}
