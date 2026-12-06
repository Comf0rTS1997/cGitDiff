using cGitDiff.Core.Bisect;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Bisect;

public sealed class BisectAutostashTests : IDisposable
{
    private readonly BisectTestServices bisect = BisectTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly IReadOnlyList<GitObjectId> ids;

    public BisectAutostashTests()
    {
        ids = BisectScenario.Linear(repo, 10, 7);
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Local_changes_are_stashed_for_the_bisect_and_restored_when_it_ends()
    {
        repo.Write("f.txt", "my work\n");
        repo.Write("untracked.txt", "new\n");
        RepoContext context = await bisect.OpenAsync(repo);

        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);

        Assert.Equal(string.Empty, repo.Git("status", "--porcelain"));
        Assert.Single(repo.Git("stash", "list").Split('\n'));

        BisectEndResult result = await bisect.Service.EndAsync(context, CancellationToken.None);

        Assert.Equal(BisectStashOutcome.Restored, result.Stash);
        Assert.Equal("my work\n", File.ReadAllText(Path.Combine(repo.Path, "f.txt")).ReplaceLineEndings("\n"));
        Assert.True(File.Exists(Path.Combine(repo.Path, "untracked.txt")));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task A_stash_from_an_earlier_session_is_not_taken_for_this_ones()
    {
        repo.Write("f.txt", "old work\n");
        repo.Stash("somebody else's stash");
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);

        BisectEndResult result = await bisect.Service.EndAsync(context, CancellationToken.None);

        Assert.Equal(BisectStashOutcome.NotUsed, result.Stash);
        Assert.Single(repo.Git("stash", "list").Split('\n'));
    }

    [Fact]
    public async Task A_marker_left_by_a_bisect_that_ended_outside_the_app_is_not_taken_for_the_next_bisect()
    {
        repo.Write("f.txt", "my work\n");
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);
        repo.Git("bisect", "reset");
        string oldStash = repo.Git("stash", "list");
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);

        BisectEndResult result = await bisect.Service.EndAsync(context, CancellationToken.None);

        Assert.Equal(BisectStashOutcome.NotUsed, result.Stash);
        Assert.Equal(oldStash, repo.Git("stash", "list"));
        Assert.Equal("10\n", File.ReadAllText(Path.Combine(repo.Path, "f.txt")).ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task The_stash_is_found_again_after_a_restart_of_the_app()
    {
        repo.Write("f.txt", "my work\n");
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);
        BisectTestServices afterRestart = new(new GitTestContext());
        RepoContext reopened = await afterRestart.OpenAsync(repo);

        BisectEndResult result = await afterRestart.Service.EndAsync(reopened, CancellationToken.None);

        Assert.Equal(BisectStashOutcome.Restored, result.Stash);
        Assert.Equal("my work\n", File.ReadAllText(Path.Combine(repo.Path, "f.txt")).ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task After_a_bisect_ended_outside_the_app_the_stashed_changes_can_be_put_back()
    {
        repo.Write("f.txt", "my work\n");
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);
        repo.Git("bisect", "reset");

        BisectStashRestore restore = await bisect.Service.RestoreStashAsync(context, CancellationToken.None);

        Assert.Equal(BisectStashOutcome.Restored, restore.Outcome);
        Assert.Equal("my work\n", File.ReadAllText(Path.Combine(repo.Path, "f.txt")).ReplaceLineEndings("\n"));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
        Assert.False(File.Exists(Path.Combine(context.GitDir, "cgitdiff-bisect-autostash")));
    }

    [Fact]
    public async Task Putting_the_stash_back_leaves_a_bisect_that_is_still_running_alone()
    {
        repo.Write("f.txt", "my work\n");
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);

        BisectStashRestore restore = await bisect.Service.RestoreStashAsync(context, CancellationToken.None);

        Assert.Equal(BisectStashOutcome.NotUsed, restore.Outcome);
        Assert.Single(repo.Git("stash", "list").Split('\n'));
        BisectEndResult ended = await bisect.Service.EndAsync(context, CancellationToken.None);
        Assert.Equal(BisectStashOutcome.Restored, ended.Stash);
    }

    [Fact]
    public async Task Putting_the_stash_back_without_a_marker_does_nothing()
    {
        repo.Write("f.txt", "old work\n");
        repo.Stash("somebody else's stash");
        RepoContext context = await bisect.OpenAsync(repo);

        BisectStashRestore restore = await bisect.Service.RestoreStashAsync(context, CancellationToken.None);

        Assert.Equal(BisectStashOutcome.NotUsed, restore.Outcome);
        Assert.Single(repo.Git("stash", "list").Split('\n'));
    }

    [Fact]
    public async Task A_stash_that_conflicts_on_the_way_back_is_kept_and_the_end_says_so()
    {
        repo.Write("f.txt", "my work\n");
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);
        repo.CheckoutDetached(ids[2].ToString());
        GitObjectId elsewhere = repo.CommitFile("f.txt", "changed under the bisect\n", "changed on the branch");
        repo.Git("update-ref", "refs/heads/main", elsewhere.ToString());

        BisectEndResult result = await bisect.Service.EndAsync(context, CancellationToken.None);

        Assert.Equal(BisectStashOutcome.KeptConflict, result.Stash);
        Assert.NotNull(result.StashNote);
        Assert.Single(repo.Git("stash", "list").Split('\n'));
        Assert.Null(await bisect.Service.ReadAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task A_reset_that_git_refuses_leaves_the_bisect_and_the_stash_alone()
    {
        repo.Write("f.txt", "my work\n");
        RepoContext context = await bisect.OpenAsync(repo);
        await bisect.Service.StartAsync(context, ids[0], ids[10], CancellationToken.None);
        repo.Write("f.txt", "edited while testing\n");

        await Assert.ThrowsAsync<GitError>(() => bisect.Service.EndAsync(context, CancellationToken.None));

        Assert.NotNull(await bisect.Service.ReadAsync(context, CancellationToken.None));
        Assert.Single(repo.Git("stash", "list").Split('\n'));
    }
}
