using cGitDiff.Core.Patch;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Patch;

public sealed class PatchServiceTests : IDisposable
{
    private readonly PatchService service;
    private readonly TempRepo source = TempRepo.Init();
    private readonly TempRepo target = TempRepo.Init();
    private readonly string patchFile;

    public PatchServiceTests()
    {
        service = new PatchService(GitTestContext.Shared.Clients, new RepoStateReader());
        source.Write("a.txt", "one\ntwo\nthree\n").CommitFile("b.txt", "bee\n", "base");
        source.Write("a.txt", "one\nTWO\nthree\n").CommitFile("c.txt", "see\n", "change a, add c");
        target.Write("a.txt", "one\ntwo\nthree\n").CommitFile("b.txt", "bee\n", "base");
        patchFile = Path.Combine(source.Root, "change.patch");
        File.WriteAllText(patchFile, source.Git("format-patch", "-1", "--stdout") + "\n");
    }

    public void Dispose()
    {
        source.Dispose();
        target.Dispose();
    }

    [Fact]
    public async Task Check_lists_the_files_and_says_the_patch_applies()
    {
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchCheckResult result = await service.CheckAsync(repo, patchFile, PatchApplyMode.WorkingTree, CancellationToken.None);

        Assert.True(result.CanApply);
        Assert.Equal(1, result.PatchCount);
        Assert.Null(result.Problem);
        Assert.Equal(["a.txt", "c.txt"], result.Files.Select(file => file.Path));
        Assert.Equal((1, 1), (result.Files[0].Added, result.Files[0].Deleted));
        Assert.Equal((1, 0), (result.Files[1].Added, result.Files[1].Deleted));
    }

    [Fact]
    public async Task Check_names_the_problem_when_the_patch_does_not_fit()
    {
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchCheckResult result = await service.CheckAsync(repo, patchFile, PatchApplyMode.WorkingTreeAndIndex, CancellationToken.None);

        Assert.False(result.CanApply);
        Assert.Equal(2, result.Files.Count);
        Assert.Contains("a.txt", result.Problem);
    }

    [Fact]
    public async Task Check_of_a_file_that_is_not_a_patch_is_a_result_not_an_exception()
    {
        string notAPatch = Path.Combine(source.Root, "notes.txt");
        File.WriteAllText(notAPatch, "just some words\n");
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchCheckResult result = await service.CheckAsync(repo, notAPatch, PatchApplyMode.WorkingTree, CancellationToken.None);

        Assert.False(result.CanApply);
        Assert.NotNull(result.Problem);
        Assert.Empty(result.Files);
    }

    [Fact]
    public async Task Check_for_git_am_tries_the_patch_on_a_scratch_index_and_says_it_fits()
    {
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchCheckResult result = await service.CheckAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None);

        Assert.True(result.CanApply);
        Assert.Null(result.Problem);
        Assert.Equal(1, result.PatchCount);
        Assert.Equal(2, result.Files.Count);
    }

    [Fact]
    public async Task Check_for_git_am_follows_a_series_where_each_patch_needs_the_one_before()
    {
        source.CommitFile("c.txt", "see\nmore\n", "extend c");
        string series = WriteMailbox("series.mbox", 2);
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchCheckResult result = await service.CheckAsync(repo, series, PatchApplyMode.Commit, CancellationToken.None);

        Assert.True(result.CanApply);
        Assert.Equal(2, result.PatchCount);
        Assert.True((await service.ApplyAsync(repo, series, PatchApplyMode.Commit, CancellationToken.None)).Succeeded);
        Assert.Equal("extend c", target.Git("log", "-1", "--format=%s"));
    }

    [Fact]
    public async Task Check_for_git_am_names_the_patch_of_the_series_that_does_not_fit()
    {
        source.CommitFile("b.txt", "BEE\n", "change b");
        string series = WriteMailbox("series.mbox", 2);
        target.CommitFile("b.txt", "something else\n", "diverge b");
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchCheckResult result = await service.CheckAsync(repo, series, PatchApplyMode.Commit, CancellationToken.None);

        Assert.False(result.CanApply);
        Assert.Equal(2, result.PatchCount);
        Assert.StartsWith("Patch 2 of 2 (change b): ", result.Problem);
        Assert.Contains("b.txt", result.Problem);
        Assert.False((await service.ApplyAsync(repo, series, PatchApplyMode.Commit, CancellationToken.None)).Succeeded);
    }

    [Fact]
    public async Task Check_for_git_am_reports_a_first_patch_that_conflicts_with_the_branch()
    {
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchCheckResult result = await service.CheckAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None);

        Assert.False(result.CanApply);
        Assert.StartsWith("Patch 1 of 1 (change a, add c): ", result.Problem);
    }

    [Fact]
    public async Task Check_for_git_am_sees_that_an_unstaged_edit_blocks_the_first_patch()
    {
        target.Write("a.txt", "one\ntwo\nthree\nlocal edit\n");
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchCheckResult result = await service.CheckAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None);

        Assert.False(result.CanApply);
        Assert.Contains("a.txt", result.Problem);
        Assert.False(target.TryGit("am", patchFile).ExitCode == 0);
        target.TryGit("am", "--abort");
    }

    [Fact]
    public async Task Check_for_git_am_refuses_a_dirty_index_the_way_git_am_does()
    {
        target.Write("extra.txt", "staged\n");
        target.Git("add", "extra.txt");
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchCheckResult result = await service.CheckAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None);

        Assert.False(result.CanApply);
        Assert.Contains("staged changes", result.Problem);
        GitResult real = target.TryGit("am", patchFile);
        Assert.NotEqual(0, real.ExitCode);
        target.TryGit("am", "--abort");
    }

    [Fact]
    public async Task Check_for_git_am_of_a_plain_diff_says_it_is_not_a_mailbox()
    {
        string plain = Path.Combine(source.Root, "plain.diff");
        File.WriteAllText(plain, source.Git("diff", "HEAD~1", "HEAD") + "\n");
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchCheckResult result = await service.CheckAsync(repo, plain, PatchApplyMode.Commit, CancellationToken.None);

        Assert.False(result.CanApply);
        Assert.StartsWith("git cannot read this file as a mailbox of patches", result.Problem);
        Assert.False(target.TryGit("am", plain).ExitCode == 0);
        target.TryGit("am", "--abort");
    }

    [Fact]
    public async Task The_am_preview_changes_nothing_in_the_repository()
    {
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);
        GitObjectId head = target.Head;
        string objectsBefore = target.Git("count-objects", "-v");

        await service.CheckAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None);

        Assert.Equal(head, target.Head);
        Assert.Equal(string.Empty, target.Git("status", "--porcelain"));
        Assert.Equal(objectsBefore, target.Git("count-objects", "-v"));
        Assert.Equal(RepoStateKind.None, (await new RepoStateReader().ReadAsync(repo, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task The_am_preview_removes_its_scratch_folder_even_though_git_made_read_only_objects_in_it()
    {
        string tempRoot = Path.Combine(source.Root, "am-temp");
        Directory.CreateDirectory(tempRoot);
        var preview = new PatchAmPreview(GitTestContext.Shared.Clients, tempRoot);
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchAmPreviewResult result = await preview.RunAsync(repo, patchFile, CancellationToken.None);

        Assert.Null(result.Problem);
        Assert.Empty(Directory.GetFileSystemEntries(tempRoot));
    }

    [Fact]
    public async Task The_am_preview_removes_its_scratch_folder_when_the_file_is_not_a_mailbox()
    {
        string tempRoot = Path.Combine(source.Root, "am-temp");
        Directory.CreateDirectory(tempRoot);
        string notAMailbox = Path.Combine(source.Root, "words.txt");
        File.WriteAllText(notAMailbox, "just some words\n");
        var preview = new PatchAmPreview(GitTestContext.Shared.Clients, tempRoot);
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchAmPreviewResult result = await preview.RunAsync(repo, notAMailbox, CancellationToken.None);

        Assert.NotNull(result.Problem);
        Assert.Empty(Directory.GetFileSystemEntries(tempRoot));
    }

    [Fact]
    public async Task Apply_to_the_working_tree_leaves_the_index_alone()
    {
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchApplyResult result = await service.ApplyAsync(repo, patchFile, PatchApplyMode.WorkingTree, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("one\nTWO\nthree\n", File.ReadAllText(Path.Combine(target.Path, "a.txt")).ReplaceLineEndings("\n"));
        Assert.Equal(string.Empty, target.Git("diff", "--cached", "--name-only"));
        Assert.Equal("a.txt", target.Git("diff", "--name-only"));
    }

    [Fact]
    public async Task Apply_with_index_stages_the_change()
    {
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        await service.ApplyAsync(repo, patchFile, PatchApplyMode.WorkingTreeAndIndex, CancellationToken.None);

        Assert.Equal("a.txt\nc.txt", target.Git("diff", "--cached", "--name-only").ReplaceLineEndings("\n"));
        Assert.Equal(string.Empty, target.Git("diff", "--name-only"));
    }

    [Fact]
    public async Task Apply_that_does_not_fit_throws_and_changes_nothing()
    {
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        await Assert.ThrowsAsync<GitError>(() => service.ApplyAsync(repo, patchFile, PatchApplyMode.WorkingTree, CancellationToken.None));

        Assert.Equal(string.Empty, target.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Am_makes_a_commit_with_the_author_and_message_of_the_mail()
    {
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchApplyResult result = await service.ApplyAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("change a, add c", target.Git("log", "-1", "--format=%s"));
        Assert.Equal("Test User", target.Git("log", "-1", "--format=%an"));
        Assert.Equal(string.Empty, target.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Am_that_stops_reports_it_and_abort_restores_the_branch()
    {
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        GitObjectId before = target.Head;
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        PatchApplyResult result = await service.ApplyAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.True(result.CanAbort);
        Assert.NotNull(result.Message);
        RepoState stopped = await new RepoStateReader().ReadAsync(repo, CancellationToken.None);
        Assert.Equal(RepoStateKind.Am, stopped.Kind);

        await service.AbortAmAsync(repo, CancellationToken.None);

        RepoState after = await new RepoStateReader().ReadAsync(repo, CancellationToken.None);
        Assert.Equal(RepoStateKind.None, after.Kind);
        Assert.Equal(before, target.Head);
    }

    [Fact]
    public async Task Am_refuses_while_an_earlier_am_is_stopped_and_leaves_that_session_alone()
    {
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);
        PatchApplyResult first = await service.ApplyAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None);
        Assert.True(first.CanAbort);
        GitObjectId headDuringAm = target.Head;

        GitError refusal = await Assert.ThrowsAsync<GitError>(() => service.ApplyAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None));

        Assert.Contains("already in progress", refusal.Message);
        RepoState state = await new RepoStateReader().ReadAsync(repo, CancellationToken.None);
        Assert.Equal(RepoStateKind.Am, state.Kind);
        Assert.Equal(headDuringAm, target.Head);
    }

    [Fact]
    public async Task Am_refuses_while_a_merge_is_waiting_for_the_user()
    {
        target.CreateMergeConflict("m.txt", "side");
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        GitError refusal = await Assert.ThrowsAsync<GitError>(() => service.ApplyAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None));

        Assert.Contains("merge is in progress", refusal.Message);
    }

    [Fact]
    public async Task Check_for_git_am_names_the_operation_that_blocks_it()
    {
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);
        await service.ApplyAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None);

        PatchCheckResult result = await service.CheckAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None);

        Assert.False(result.CanApply);
        Assert.Contains("already in progress", result.Problem);
        Assert.Equal(2, result.Files.Count);
    }

    [Fact]
    public async Task Apply_to_the_working_tree_is_not_blocked_by_an_unfinished_am()
    {
        target.CommitFile("a.txt", "one\nsomething else\nthree\n", "diverge");
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);
        await service.ApplyAsync(repo, patchFile, PatchApplyMode.Commit, CancellationToken.None);
        target.TryGit("add", "-A");

        PatchCheckResult result = await service.CheckAsync(repo, patchFile, PatchApplyMode.WorkingTree, CancellationToken.None);

        Assert.DoesNotContain("already in progress", result.Problem ?? string.Empty);
    }

    private string WriteMailbox(string name, int commits)
    {
        string path = Path.Combine(source.Root, name);
        File.WriteAllText(path, source.Git("format-patch", "-" + commits, "--stdout") + "\n");
        return path;
    }

    [Fact]
    public void Numstat_parser_reads_counts_binary_files_and_paths_with_spaces()
    {
        const string output = "3\t1\tsrc/a.txt\0-\t-\tlogo.png\00\t2\tsp ace.txt\0";

        IReadOnlyList<PatchFileChange> files = PatchNumstatParser.Parse(output);

        Assert.Equal(3, files.Count);
        Assert.Equal(new PatchFileChange("src/a.txt", 3, 1, false), files[0]);
        Assert.Equal(new PatchFileChange("logo.png", 0, 0, true), files[1]);
        Assert.Equal("sp ace.txt", files[2].Path);
    }

    [Fact]
    public async Task A_patch_path_that_looks_like_an_option_is_refused()
    {
        RepoContext repo = await GitTestContext.Shared.OpenAsync(target.Path);

        await Assert.ThrowsAsync<GitError>(() => service.ApplyAsync(repo, "--reject", PatchApplyMode.WorkingTree, CancellationToken.None));
    }
}
