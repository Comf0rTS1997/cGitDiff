using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Repo;

public sealed class RepoReftableTests : IDisposable
{
    private readonly GitTestContext context = GitTestContext.Shared;
    private readonly TempRepo repo = TempRepo.InitReftable();

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public void The_head_file_of_a_reftable_repository_is_only_a_stub()
    {
        Assert.Equal("ref: refs/heads/.invalid", File.ReadAllText(Path.Combine(repo.Path, ".git", "HEAD")).Trim());
    }

    [Fact]
    public async Task The_current_branch_is_the_head_not_the_invalid_stub()
    {
        GitObjectId first = repo.CommitFile("a.txt", "one\n", "first");

        RepoRefs refs = await GetRefsAsync();

        Assert.Equal("main", refs.Head.BranchName);
        Assert.False(refs.Head.IsDetached);
        Assert.Equal(first, refs.Head.Id);
        Assert.DoesNotContain(refs.Branches, branch => branch.Name == ".invalid");
    }

    [Fact]
    public async Task A_detached_head_is_found_through_git()
    {
        GitObjectId first = repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("a.txt", "two\n", "second");
        repo.CheckoutDetached(first.ToString());

        RepoRefs refs = await GetRefsAsync();

        Assert.True(refs.Head.IsDetached);
        Assert.Equal(first, refs.Head.Id);
    }

    [Fact]
    public async Task An_unborn_branch_keeps_its_name_and_has_no_commit()
    {
        RepoRefs refs = await GetRefsAsync();

        Assert.Equal("main", refs.Head.BranchName);
        Assert.True(refs.Head.Id.IsEmpty);
    }

    [Fact]
    public async Task The_state_reader_sees_the_branch_and_a_cherry_pick_stopped_on_a_conflict()
    {
        repo.CommitFile("a.txt", "base\n", "base");
        repo.CheckoutNew("side");
        GitObjectId side = repo.CommitFile("a.txt", "side\n", "side change");
        repo.Checkout("main");
        repo.CommitFile("a.txt", "main\n", "main change");
        Assert.NotEqual(0, repo.TryGit("cherry-pick", side.ToString()).ExitCode);
        Assert.False(File.Exists(Path.Combine(repo.Path, ".git", "CHERRY_PICK_HEAD")), "This git keeps pseudo-refs in the files after all, so the reftable path is not exercised.");

        RepoState state = await new RepoStateReader(context.Clients).ReadAsync(await context.OpenAsync(repo.Path), CancellationToken.None);

        Assert.Equal(RepoStateKind.CherryPick, state.Kind);
        Assert.Equal("main", state.Head.BranchName);
    }

    [Fact]
    public async Task The_state_reader_sees_a_merge_stopped_on_a_conflict()
    {
        repo.CreateMergeConflict("a.txt", "side");

        RepoState state = await new RepoStateReader(context.Clients).ReadAsync(await context.OpenAsync(repo.Path), CancellationToken.None);

        Assert.Equal(RepoStateKind.Merge, state.Kind);
    }

    [Fact]
    public async Task The_state_reader_sees_a_clean_reftable_repository_as_idle_on_its_branch()
    {
        repo.CommitFile("a.txt", "one\n", "first");

        RepoState state = await new RepoStateReader(context.Clients).ReadAsync(await context.OpenAsync(repo.Path), CancellationToken.None);

        Assert.Equal(RepoStateKind.None, state.Kind);
        Assert.Equal("main", state.Head.BranchName);
    }

    [Fact]
    public async Task A_commit_raises_a_refs_event_in_a_reftable_repository()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        using var watcher = new RepoWatcher(await context.OpenAsync(repo.Path), TimeSpan.FromMilliseconds(150));
        var seen = new List<RepoChangeFlags>();
        watcher.Changed += (_, e) =>
        {
            lock (seen)
            {
                seen.Add(e.Flags);
            }
        };

        repo.Git("commit", "--allow-empty", "-m", "second");

        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(8);

        while (DateTime.UtcNow < deadline)
        {
            lock (seen)
            {
                if (seen.Any(flags => flags.HasFlag(RepoChangeFlags.Refs)))
                {
                    return;
                }
            }

            await Task.Delay(50);
        }

        Assert.Fail("No Refs event arrived for a commit in a reftable repository.");
    }

    private async Task<RepoRefs> GetRefsAsync()
    {
        return await new RepoRefService(context.Clients).GetRefsAsync(await context.OpenAsync(repo.Path), CancellationToken.None);
    }
}
