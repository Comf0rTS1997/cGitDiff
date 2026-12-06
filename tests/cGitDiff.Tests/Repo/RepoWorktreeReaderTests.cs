using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Repo;

public sealed class RepoWorktreeReaderTests : IDisposable
{
    private readonly GitTestContext context = GitTestContext.Shared;
    private readonly TempRepo repo = TempRepo.Init();

    public RepoWorktreeReaderTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task A_repository_without_linked_worktrees_lists_only_the_main_one()
    {
        IReadOnlyList<RepoWorktreeInfo> list = await ListAsync();

        RepoWorktreeInfo main = Assert.Single(list);
        Assert.True(main.IsMain);
        Assert.True(main.FolderExists);
        Assert.Equal("main", main.BranchName);
        Assert.Equal(repo.Head, main.HeadId);
    }

    [Fact]
    public async Task Linked_worktrees_are_listed_with_branch_lock_and_prune_state()
    {
        repo.AddWorktree("kept", "kept-branch", true);
        repo.AddWorktree("locked", "locked-branch", true);
        repo.Git("worktree", "lock", repo.WorktreePath("locked"), "--reason", "slow disk");
        repo.AddWorktree("gone", "gone-branch", true);
        TempDirectory.Delete(repo.WorktreePath("gone"));

        IReadOnlyList<RepoWorktreeInfo> list = await ListAsync();

        Assert.Equal(4, list.Count);
        RepoWorktreeInfo kept = list.Single(w => w.DisplayName == "kept");
        Assert.False(kept.IsMain);
        Assert.True(kept.FolderExists);
        Assert.Equal("kept-branch", kept.BranchName);
        RepoWorktreeInfo locked = list.Single(w => w.DisplayName == "locked");
        Assert.True(locked.IsLocked);
        Assert.Equal("slow disk", locked.LockReason);
        RepoWorktreeInfo gone = list.Single(w => w.DisplayName == "gone");
        Assert.False(gone.FolderExists);
        Assert.True(gone.IsPrunable);
    }

    [Fact]
    public async Task A_detached_worktree_has_no_branch()
    {
        repo.Git("worktree", "add", "--detach", repo.WorktreePath("loose"));

        RepoWorktreeInfo loose = (await ListAsync()).Single(w => w.DisplayName == "loose");

        Assert.True(loose.IsDetached);
        Assert.Null(loose.BranchName);
    }

    private async Task<IReadOnlyList<RepoWorktreeInfo>> ListAsync()
    {
        RepoContext opened = await context.OpenAsync(repo.Path);
        return await new RepoWorktreeReader(context.Clients).ListAsync(opened, CancellationToken.None);
    }
}
