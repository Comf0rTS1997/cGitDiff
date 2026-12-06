using cGitDiff.Core.Repo;
using cGitDiff.Core.Worktree;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Worktree;

public sealed class WorktreeServiceTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly RepoWorktreeReader reader;

    public WorktreeServiceTests()
    {
        reader = new RepoWorktreeReader(ops.Context.Clients);
        repo.CommitFile("a.txt", "one\n", "first");
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Add_checks_out_an_existing_branch_in_a_new_folder()
    {
        repo.Branch("feature");
        string path = repo.WorktreePath("wt-feature");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Worktrees.AddAsync(context, new WorktreeAddRequest(path, WorktreeBranchMode.Existing, "feature", null, false, null), CancellationToken.None);

        RepoWorktreeInfo added = await FindAsync(context, path);
        Assert.Equal("feature", added.BranchName);
        Assert.False(added.IsLocked);
    }

    [Fact]
    public async Task Add_with_a_new_branch_starts_it_at_the_given_commit()
    {
        GitObjectId first = repo.Head;
        repo.CommitFile("a.txt", "two\n", "second");
        string path = repo.WorktreePath("wt-new");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Worktrees.AddAsync(context, new WorktreeAddRequest(path, WorktreeBranchMode.New, "topic", first.ToString(), false, null), CancellationToken.None);

        RepoWorktreeInfo added = await FindAsync(context, path);
        Assert.Equal("topic", added.BranchName);
        Assert.Equal(first, added.HeadId);
    }

    [Fact]
    public async Task Add_with_a_new_branch_and_no_start_point_starts_at_head()
    {
        string path = repo.WorktreePath("wt-new");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Worktrees.AddAsync(context, new WorktreeAddRequest(path, WorktreeBranchMode.New, "topic", null, false, null), CancellationToken.None);

        Assert.Equal(repo.Head, (await FindAsync(context, path)).HeadId);
    }

    [Fact]
    public async Task Add_detached_checks_out_the_commit_without_a_branch()
    {
        GitObjectId first = repo.Head;
        string path = repo.WorktreePath("wt-detached");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Worktrees.AddAsync(context, new WorktreeAddRequest(path, WorktreeBranchMode.Detached, null, first.ToString(), false, null), CancellationToken.None);

        RepoWorktreeInfo added = await FindAsync(context, path);
        Assert.True(added.IsDetached);
        Assert.Equal(first, added.HeadId);
    }

    [Fact]
    public async Task Add_with_lock_keeps_the_reason()
    {
        string path = repo.WorktreePath("wt-locked");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Worktrees.AddAsync(context, new WorktreeAddRequest(path, WorktreeBranchMode.New, "topic", null, true, "on a usb stick"), CancellationToken.None);

        RepoWorktreeInfo added = await FindAsync(context, path);
        Assert.True(added.IsLocked);
        Assert.Equal("on a usb stick", added.LockReason);
    }

    [Fact]
    public async Task Add_of_a_branch_that_is_checked_out_elsewhere_is_refused()
    {
        string path = repo.WorktreePath("wt-main");
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(
            () => ops.Worktrees.AddAsync(context, new WorktreeAddRequest(path, WorktreeBranchMode.Existing, "main", null, false, null), CancellationToken.None));

        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task Remove_deletes_a_clean_worktree()
    {
        string path = await AddLinkedAsync("wt-clean", "topic");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Worktrees.RemoveAsync(context, path, false, CancellationToken.None);

        Assert.False(Directory.Exists(path));
        Assert.Single(await reader.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task Remove_without_force_refuses_a_dirty_worktree_and_with_force_removes_it()
    {
        string path = await AddLinkedAsync("wt-dirty", "topic");
        File.WriteAllText(Path.Combine(path, "a.txt"), "dirty\n");
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(() => ops.Worktrees.RemoveAsync(context, path, false, CancellationToken.None));
        Assert.True(Directory.Exists(path));

        await ops.Worktrees.RemoveAsync(context, path, true, CancellationToken.None);
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task Remove_with_force_does_not_override_a_lock_so_a_lock_taken_late_still_protects()
    {
        string path = await AddLinkedAsync("wt-locked", "topic");
        File.WriteAllText(Path.Combine(path, "a.txt"), "dirty\n");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Worktrees.LockAsync(context, path, "keep", CancellationToken.None);

        await Assert.ThrowsAsync<GitError>(() => ops.Worktrees.RemoveAsync(context, path, false, CancellationToken.None));
        await Assert.ThrowsAsync<GitError>(() => ops.Worktrees.RemoveAsync(context, path, true, CancellationToken.None));
        Assert.True(Directory.Exists(path));

        await ops.Worktrees.UnlockAsync(context, path, CancellationToken.None);
        await ops.Worktrees.RemoveAsync(context, path, true, CancellationToken.None);
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task Add_with_a_new_branch_from_a_remote_ref_does_not_track_it()
    {
        using TempRepo origin = TempRepo.InitBare();
        repo.AddRemote("origin", origin);
        repo.Git("push", "-u", "origin", "main");
        string path = repo.WorktreePath("wt-from-remote");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Worktrees.AddAsync(context, new WorktreeAddRequest(path, WorktreeBranchMode.New, "topic", "origin/main", false, null), CancellationToken.None);

        Assert.Equal(string.Empty, repo.TryGit("config", "--get", "branch.topic.merge").StdoutText.Trim());
        Assert.Equal("topic", (await FindAsync(context, path)).BranchName);
    }

    [Fact]
    public async Task The_main_worktree_cannot_be_removed()
    {
        await AddLinkedAsync("wt-other", "topic");
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(() => ops.Worktrees.RemoveAsync(context, repo.Path, true, CancellationToken.None));

        Assert.True(Directory.Exists(repo.Path));
    }

    [Fact]
    public async Task Lock_and_unlock_change_the_lock_state_and_keep_the_reason()
    {
        string path = await AddLinkedAsync("wt-lock", "topic");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Worktrees.LockAsync(context, path, "do not touch", CancellationToken.None);
        RepoWorktreeInfo locked = await FindAsync(context, path);
        Assert.True(locked.IsLocked);
        Assert.Equal("do not touch", locked.LockReason);

        await ops.Worktrees.UnlockAsync(context, path, CancellationToken.None);
        Assert.False((await FindAsync(context, path)).IsLocked);
    }

    [Fact]
    public async Task Lock_without_a_reason_is_allowed()
    {
        string path = await AddLinkedAsync("wt-lock", "topic");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Worktrees.LockAsync(context, path, null, CancellationToken.None);

        Assert.True((await FindAsync(context, path)).IsLocked);
    }

    [Fact]
    public async Task Move_relocates_the_worktree_folder()
    {
        string path = await AddLinkedAsync("wt-move", "topic");
        string moved = repo.WorktreePath("wt-moved");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Worktrees.MoveAsync(context, path, moved, CancellationToken.None);

        Assert.False(Directory.Exists(path));
        Assert.Equal("topic", (await FindAsync(context, moved)).BranchName);
    }

    [Fact]
    public async Task Prune_dry_run_lists_a_vanished_worktree_without_removing_its_record()
    {
        string path = await AddLinkedAsync("wt-gone", "topic");
        TempDirectory.Delete(path);
        RepoContext context = await ops.OpenAsync(repo);

        IReadOnlyList<string> preview = await ops.Worktrees.PruneAsync(context, true, CancellationToken.None);

        string line = Assert.Single(preview);
        Assert.Contains("wt-gone", line);
        Assert.Equal(2, (await reader.ListAsync(context, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task Prune_removes_the_record_of_a_vanished_worktree_and_returns_what_it_removed()
    {
        string path = await AddLinkedAsync("wt-gone", "topic");
        TempDirectory.Delete(path);
        RepoContext context = await ops.OpenAsync(repo);

        IReadOnlyList<string> removed = await ops.Worktrees.PruneAsync(context, false, CancellationToken.None);

        Assert.Single(removed);
        Assert.Single(await reader.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task Prune_with_nothing_stale_returns_an_empty_list()
    {
        await AddLinkedAsync("wt-fine", "topic");
        RepoContext context = await ops.OpenAsync(repo);

        Assert.Empty(await ops.Worktrees.PruneAsync(context, false, CancellationToken.None));
    }

    [Fact]
    public async Task Repair_reconnects_linked_worktrees_after_the_main_folder_moved()
    {
        string path = await AddLinkedAsync("wt-linked", "topic");
        string movedRepo = Path.Combine(repo.Root, "repo-moved");
        Directory.Move(repo.Path, movedRepo);
        Assert.NotEqual(0, repo.TryGitIn(path, "status").ExitCode);
        RepoContext context = await ops.OpenAsync(movedRepo);

        await ops.Worktrees.RepairAsync(context, CancellationToken.None);

        Assert.Equal(0, repo.TryGitIn(path, "status").ExitCode);
    }

    [Fact]
    public async Task A_path_that_looks_like_an_option_is_refused()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(
            () => ops.Worktrees.AddAsync(context, new WorktreeAddRequest("--force", WorktreeBranchMode.Detached, null, null, false, null), CancellationToken.None));
    }

    private async Task<string> AddLinkedAsync(string folder, string branch)
    {
        string path = repo.WorktreePath(folder);
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Worktrees.AddAsync(context, new WorktreeAddRequest(path, WorktreeBranchMode.New, branch, null, false, null), CancellationToken.None);
        return path;
    }

    private async Task<RepoWorktreeInfo> FindAsync(RepoContext context, string path)
    {
        IReadOnlyList<RepoWorktreeInfo> all = await reader.ListAsync(context, CancellationToken.None);
        string wanted = Path.GetFullPath(path).TrimEnd('\\', '/');
        return all.Single(w => string.Equals(Path.GetFullPath(w.Path).TrimEnd('\\', '/'), wanted, StringComparison.OrdinalIgnoreCase));
    }
}
