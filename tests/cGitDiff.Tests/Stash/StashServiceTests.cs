using cGitDiff.Core.Diff;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Stash;

public sealed class StashServiceTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();

    public StashServiceTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.CommitFile("b.txt", "bee\n", "second");
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Push_stashes_tracked_changes_and_cleans_the_worktree()
    {
        repo.Write("a.txt", "changed\n");
        RepoContext context = await ops.OpenAsync(repo);

        bool stashed = await ops.Stashes.PushAsync(context, Request(null), CancellationToken.None);

        Assert.True(stashed);
        Assert.Equal(string.Empty, repo.Git("status", "--porcelain"));
        Assert.Single(repo.Git("stash", "list").Split('\n'));
    }

    [Fact]
    public async Task Push_with_nothing_to_stash_returns_false_and_creates_no_stash()
    {
        RepoContext context = await ops.OpenAsync(repo);

        bool stashed = await ops.Stashes.PushAsync(context, Request(null), CancellationToken.None);

        Assert.False(stashed);
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task Push_with_a_message_uses_it_as_the_stash_name()
    {
        repo.Write("a.txt", "changed\n");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Stashes.PushAsync(context, Request("half done"), CancellationToken.None);

        StashEntry entry = Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None));
        Assert.Equal("half done", entry.Message);
        Assert.Equal("main", entry.Branch);
        Assert.Equal(0, entry.Index);
    }

    [Fact]
    public async Task Push_can_include_untracked_files()
    {
        repo.Write("new.txt", "fresh\n");
        RepoContext context = await ops.OpenAsync(repo);
        StashPushRequest request = new(null, true, false, false, []);

        bool stashed = await ops.Stashes.PushAsync(context, request, CancellationToken.None);

        Assert.True(stashed);
        Assert.False(File.Exists(Path.Combine(repo.Path, "new.txt")));
    }

    [Fact]
    public async Task Push_without_untracked_leaves_new_files_alone()
    {
        repo.Write("new.txt", "fresh\n");
        RepoContext context = await ops.OpenAsync(repo);

        bool stashed = await ops.Stashes.PushAsync(context, Request(null), CancellationToken.None);

        Assert.False(stashed);
        Assert.True(File.Exists(Path.Combine(repo.Path, "new.txt")));
    }

    [Fact]
    public async Task Push_staged_only_stashes_the_index_and_keeps_unstaged_edits()
    {
        repo.Write("a.txt", "staged edit\n");
        repo.Git("add", "a.txt");
        repo.Write("b.txt", "unstaged edit\n");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Stashes.PushAsync(context, new StashPushRequest(null, false, false, true, []), CancellationToken.None);

        Assert.Equal(" M b.txt", repo.Git("status", "--porcelain"));
        Assert.Equal("a.txt", repo.Git("stash", "show", "--name-only", "stash@{0}"));
    }

    [Fact]
    public async Task Push_with_keep_index_leaves_staged_changes_in_place()
    {
        repo.Write("a.txt", "staged edit\n");
        repo.Git("add", "a.txt");
        repo.Write("b.txt", "unstaged edit\n");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Stashes.PushAsync(context, new StashPushRequest(null, false, true, false, []), CancellationToken.None);

        Assert.Equal("M  a.txt", repo.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Push_with_paths_stashes_only_those_files_even_when_the_name_has_glob_characters()
    {
        repo.CommitFile("[x].txt", "x\n", "bracket file");
        repo.Write("a.txt", "changed a\n");
        repo.Write("[x].txt", "changed x\n");
        repo.Write("b.txt", "changed b\n");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Stashes.PushAsync(context, new StashPushRequest(null, false, false, false, ["[x].txt"]), CancellationToken.None);

        Assert.Equal(" M a.txt\n M b.txt", repo.Git("status", "--porcelain").ReplaceLineEndings("\n"));
        Assert.Equal("[x].txt", repo.Git("stash", "show", "--name-only", "stash@{0}"));
    }

    [Fact]
    public async Task List_returns_newest_first_with_branch_message_and_time()
    {
        repo.Write("a.txt", "one change\n");
        repo.Stash("older");
        repo.CheckoutNew("feature");
        repo.Write("a.txt", "two change\n");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Stashes.PushAsync(context, Request("newer"), CancellationToken.None);

        IReadOnlyList<StashEntry> entries = await ops.Stashes.ListAsync(context, CancellationToken.None);

        Assert.Equal(["newer", "older"], entries.Select(e => e.Message).ToArray());
        Assert.Equal(["feature", "main"], entries.Select(e => e.Branch ?? string.Empty).ToArray());
        Assert.Equal([0, 1], entries.Select(e => e.Index).ToArray());
        Assert.True(entries[0].Time > entries[1].Time);
        Assert.Equal(repo.Git("rev-parse", "stash@{0}"), entries[0].Id.ToString());
    }

    [Fact]
    public async Task List_of_a_repository_without_stashes_is_empty()
    {
        RepoContext context = await ops.OpenAsync(repo);

        Assert.Empty(await ops.Stashes.ListAsync(context, CancellationToken.None));
    }

    [Fact]
    public async Task List_reports_no_branch_for_a_stash_made_on_a_detached_head()
    {
        repo.CheckoutDetached("HEAD");
        repo.Write("a.txt", "changed\n");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Stashes.PushAsync(context, Request(null), CancellationToken.None);

        StashEntry entry = Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None));

        Assert.Null(entry.Branch);
    }

    [Fact]
    public async Task Apply_restores_the_changes_and_keeps_the_stash()
    {
        repo.Write("a.txt", "changed\n");
        repo.Stash("keep me");
        RepoContext context = await ops.OpenAsync(repo);

        GitObjectId stash = await NewestAsync(context);
        MergeOperationOutcome outcome = await ops.Stashes.ApplyAsync(context, stash, StashRestoreMode.WithIndex, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(" M a.txt", repo.Git("status", "--porcelain"));
        Assert.NotEqual(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task Pop_restores_the_changes_and_drops_the_stash()
    {
        repo.Write("a.txt", "changed\n");
        repo.Stash("pop me");
        RepoContext context = await ops.OpenAsync(repo);

        GitObjectId stash = await NewestAsync(context);
        MergeOperationOutcome outcome = await ops.Stashes.PopAsync(context, stash, StashRestoreMode.WithIndex, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(" M a.txt", repo.Git("status", "--porcelain"));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task Pop_that_conflicts_is_a_stopped_outcome_and_keeps_the_stash()
    {
        repo.Write("a.txt", "stashed\n");
        repo.Stash("conflicting");
        repo.CommitFile("a.txt", "committed later\n", "later edit");
        RepoContext context = await ops.OpenAsync(repo);

        GitObjectId stash = await NewestAsync(context);
        MergeOperationOutcome outcome = await ops.Stashes.PopAsync(context, stash, StashRestoreMode.WithIndex, CancellationToken.None);

        Assert.Equal(MergeOperationOutcome.Stopped, outcome);
        Assert.Equal("a.txt", repo.Git("diff", "--name-only", "--diff-filter=U"));
        Assert.NotEqual(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task Apply_over_local_edits_of_the_same_file_is_refused_with_git_message()
    {
        repo.Write("a.txt", "stashed\n");
        repo.Stash("one");
        repo.Write("a.txt", "local\n");
        RepoContext context = await ops.OpenAsync(repo);

        GitObjectId stash = await NewestAsync(context);
        GitError error = await Assert.ThrowsAsync<GitError>(() => ops.Stashes.ApplyAsync(context, stash, StashRestoreMode.WithIndex, CancellationToken.None));

        Assert.Contains("would be overwritten", error.Stderr);
        Assert.Equal("local\n", File.ReadAllText(Path.Combine(repo.Path, "a.txt")).ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task Drop_removes_only_the_chosen_stash()
    {
        repo.Write("a.txt", "older change\n");
        repo.Stash("older");
        repo.Write("a.txt", "newer change\n");
        repo.Stash("newer");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Stashes.DropAsync(context, 1, CancellationToken.None);

        StashEntry left = Assert.Single(await ops.Stashes.ListAsync(context, CancellationToken.None));
        Assert.Equal("newer", left.Message);
    }

    [Fact]
    public async Task Branch_creates_a_branch_with_the_stash_applied_and_drops_it()
    {
        repo.Write("a.txt", "stashed\n");
        repo.Stash("to a branch");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Stashes.BranchAsync(context, 0, "from-stash", CancellationToken.None);

        Assert.Equal("from-stash", repo.Git("branch", "--show-current"));
        Assert.Equal(" M a.txt", repo.Git("status", "--porcelain"));
        Assert.Equal(string.Empty, repo.Git("stash", "list"));
    }

    [Fact]
    public async Task Get_files_lists_modified_deleted_and_untracked_files_of_a_stash()
    {
        repo.Write("a.txt", "changed\n");
        repo.Delete("b.txt");
        repo.Write("new.txt", "fresh\n");
        RepoContext context = await ops.OpenAsync(repo);
        await ops.Stashes.PushAsync(context, new StashPushRequest(null, true, false, false, []), CancellationToken.None);

        IReadOnlyList<DiffFileChange> files = await ops.Stashes.GetFilesAsync(context, 0, CancellationToken.None);

        Assert.Equal(
            [
                ("a.txt", DiffFileChangeStatus.Modified),
                ("b.txt", DiffFileChangeStatus.Deleted),
                ("new.txt", DiffFileChangeStatus.Added),
            ],
            files.OrderBy(f => f.Path, StringComparer.Ordinal).Select(f => (f.Path, f.Status)).ToArray());
    }

    [Fact]
    public async Task Get_files_reports_a_staged_rename_with_its_old_path()
    {
        repo.Rename("a.txt", "renamed.txt");
        repo.Stash("rename");
        RepoContext context = await ops.OpenAsync(repo);

        IReadOnlyList<DiffFileChange> files = await ops.Stashes.GetFilesAsync(context, 0, CancellationToken.None);

        DiffFileChange file = Assert.Single(files);
        Assert.Equal(DiffFileChangeStatus.Renamed, file.Status);
        Assert.Equal("renamed.txt", file.Path);
        Assert.Equal("a.txt", file.OldPath);
    }

    [Fact]
    public async Task A_negative_stash_index_is_a_caller_bug()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ops.Stashes.DropAsync(context, -1, CancellationToken.None));
    }

    private async Task<GitObjectId> NewestAsync(RepoContext context)
    {
        return (await ops.Stashes.ListAsync(context, CancellationToken.None))[0].Id;
    }

    private static StashPushRequest Request(string? message)
    {
        return new StashPushRequest(message, false, false, false, []);
    }
}
