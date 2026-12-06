using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;

namespace cGitDiff.Tests.Changes;

public sealed class ChangesStatusServiceTests : IDisposable
{
    private readonly GitTestContext context = GitTestContext.Shared;
    private readonly StatusService service;
    private readonly TempRepo repo = TempRepo.Init();

    public ChangesStatusServiceTests()
    {
        service = new StatusService(context.Clients);
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Reports_staged_unstaged_and_untracked_paths()
    {
        repo.CommitFile("tracked.txt", "one\n", "first");
        repo.Write("tracked.txt", "two\n").Write("staged.txt", "new\n").Write("untracked.txt", "x\n");
        repo.Git("add", "staged.txt");

        StatusWorkingTree status = await ReadAsync(StatusUntrackedMode.All);

        StatusEntry tracked = Entry(status, "tracked.txt");
        Assert.True(tracked.IsUnstaged);
        Assert.False(tracked.IsStaged);
        Assert.Equal(StatusCode.Modified, tracked.WorktreeStatus);
        Assert.True(Entry(status, "staged.txt").IsStaged);
        Assert.Equal(StatusCode.Added, Entry(status, "staged.txt").IndexStatus);
        Assert.True(Entry(status, "untracked.txt").IsUntracked);
    }

    [Fact]
    public async Task Lists_untracked_folders_whole_in_normal_mode_and_file_by_file_in_all_mode()
    {
        repo.CommitFile("a.txt", "a\n", "first");
        repo.Write("newdir/one.txt", "1\n").Write("newdir/two.txt", "2\n");

        StatusWorkingTree normal = await ReadAsync(StatusUntrackedMode.Normal);
        StatusWorkingTree all = await ReadAsync(StatusUntrackedMode.All);
        StatusWorkingTree none = await ReadAsync(StatusUntrackedMode.No);

        Assert.Equal(["newdir/"], normal.Entries.Select(e => e.Path).ToArray());
        Assert.Equal(["newdir/one.txt", "newdir/two.txt"], all.Entries.Select(e => e.Path).Order().ToArray());
        Assert.Empty(none.Entries);
    }

    [Fact]
    public async Task The_default_overload_uses_the_normal_untracked_mode()
    {
        repo.CommitFile("a.txt", "a\n", "first");
        repo.Write("newdir/one.txt", "1\n");
        RepoContext ctx = await context.OpenAsync(repo.Path);

        StatusWorkingTree status = await service.GetStatusAsync(ctx, CancellationToken.None);

        Assert.Equal("newdir/", Assert.Single(status.Entries).Path);
    }

    [Fact]
    public async Task Reports_a_rename_with_its_original_path()
    {
        repo.CommitFile("old name.txt", "same content\nline two\nline three\n", "first");
        repo.Rename("old name.txt", "new name.txt");

        StatusWorkingTree status = await ReadAsync(StatusUntrackedMode.All);

        StatusEntry rename = Assert.Single(status.Entries);
        Assert.Equal("new name.txt", rename.Path);
        Assert.Equal("old name.txt", rename.OriginalPath);
        Assert.Equal(StatusCode.Renamed, rename.IndexStatus);
    }

    [Fact]
    public async Task Reports_conflicted_paths_with_their_kind()
    {
        repo.CreateMergeConflict("c.txt", "side");

        StatusWorkingTree status = await ReadAsync(StatusUntrackedMode.All);

        StatusEntry conflict = Entry(status, "c.txt");
        Assert.Equal(StatusConflictKind.BothModified, conflict.Conflict);
        Assert.True(conflict.IsConflicted);
        Assert.False(conflict.IsStaged);
    }

    [Fact]
    public async Task Reports_the_branch_upstream_and_distance()
    {
        using TempRepo origin = TempRepo.InitBare();
        repo.CommitFile("a.txt", "a\n", "first");
        repo.AddRemote("origin", origin);
        repo.Git("push", "-u", "origin", "main");
        repo.CommitFile("b.txt", "b\n", "second");

        StatusBranchHeader header = (await ReadAsync(StatusUntrackedMode.All)).Header;

        Assert.Equal("main", header.Branch);
        Assert.Equal("origin/main", header.Upstream);
        Assert.Equal(1, header.Ahead);
        Assert.Equal(0, header.Behind);
        Assert.Equal(repo.Head, header.HeadId);
    }

    [Fact]
    public async Task Tells_an_upstream_that_was_deleted_on_the_remote_from_one_in_sync()
    {
        using TempRepo origin = TempRepo.InitBare();
        repo.CommitFile("a.txt", "a\n", "first");
        repo.AddRemote("origin", origin);
        repo.Git("push", "-u", "origin", "main");
        repo.CheckoutNew("feat");
        repo.Git("push", "-u", "origin", "feat");

        StatusBranchHeader inSync = (await ReadAsync(StatusUntrackedMode.All)).Header;
        repo.Git("push", "origin", "--delete", "feat");
        repo.Git("fetch", "--prune", "origin");
        StatusBranchHeader gone = (await ReadAsync(StatusUntrackedMode.All)).Header;

        Assert.False(inSync.UpstreamGone);
        Assert.True(gone.UpstreamGone);
        Assert.Equal("origin/feat", gone.Upstream);
        Assert.Equal(0, gone.Ahead);
    }

    [Fact]
    public async Task Reports_an_unborn_branch_and_its_untracked_files()
    {
        repo.Write("first.txt", "x\n");

        StatusWorkingTree status = await ReadAsync(StatusUntrackedMode.All);

        Assert.True(status.Header.HeadId.IsEmpty);
        Assert.Equal("main", status.Header.Branch);
        Assert.Equal("first.txt", Assert.Single(status.Entries).Path);
    }

    [Fact]
    public async Task Reports_a_detached_head()
    {
        GitObjectId first = repo.CommitFile("a.txt", "a\n", "first");
        repo.CommitFile("a.txt", "b\n", "second");
        repo.CheckoutDetached(first.ToString());

        StatusBranchHeader header = (await ReadAsync(StatusUntrackedMode.All)).Header;

        Assert.True(header.IsDetached);
        Assert.Equal(first, header.HeadId);
    }

    [Fact]
    public async Task Handles_paths_with_spaces_and_non_ascii_characters()
    {
        repo.CommitFile("base.txt", "a\n", "first");
        repo.Write("my folder/über file.txt", "x\n");

        StatusWorkingTree status = await ReadAsync(StatusUntrackedMode.All);

        Assert.Equal("my folder/über file.txt", Assert.Single(status.Entries).Path);
    }

    [Fact]
    public async Task Counts_the_changes_of_a_worktree_by_its_path()
    {
        repo.CommitFile("tracked.txt", "one\n", "first");
        repo.Write("tracked.txt", "two\n").Write("staged.txt", "new\n").Write("untracked.txt", "x\n");
        repo.Git("add", "staged.txt");

        StatusCounts counts = await service.CountAsync(repo.Path, CancellationToken.None);

        Assert.Equal(1, counts.Staged);
        Assert.Equal(2, counts.Unstaged);
        Assert.Equal(0, counts.Conflicted);
        Assert.False(counts.IsClean);
    }

    [Fact]
    public async Task Counts_a_clean_linked_worktree_as_clean()
    {
        repo.CommitFile("a.txt", "a\n", "first");
        repo.AddWorktree("linked", "side", true);

        StatusCounts counts = await service.CountAsync(repo.WorktreePath("linked"), CancellationToken.None);

        Assert.True(counts.IsClean);
    }

    [Fact]
    public async Task A_cancelled_read_throws_and_does_not_hang()
    {
        repo.CommitFile("a.txt", "a\n", "first");
        RepoContext ctx = await context.OpenAsync(repo.Path);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetStatusAsync(ctx, StatusUntrackedMode.All, cancelled.Token));
    }

    private static StatusEntry Entry(StatusWorkingTree status, string path)
    {
        return Assert.Single(status.Entries, entry => entry.Path == path);
    }

    private async Task<StatusWorkingTree> ReadAsync(StatusUntrackedMode mode)
    {
        RepoContext ctx = await context.OpenAsync(repo.Path);
        return await service.GetStatusAsync(ctx, mode, CancellationToken.None);
    }
}
