using cGitDiff.Core.Repo;
using cGitDiff.Core.Staging;

namespace cGitDiff.Tests.Changes;

public sealed class ChangesStagingServiceTests : IDisposable
{
    private const int ManyPaths = 3000;

    private readonly GitTestContext context = GitTestContext.Shared;
    private readonly StagingService service;
    private readonly TempRepo repo = TempRepo.Init();

    public ChangesStagingServiceTests()
    {
        service = new StagingService(context.Clients);
    }

    public void Dispose()
    {
        repo.Dispose();
    }

    [Fact]
    public async Task Stage_adds_new_modified_and_deleted_files_with_special_names()
    {
        repo.Write("gone.txt", "x\n").Write("changed.txt", "1\n");
        repo.Commit("first");
        repo.Delete("gone.txt");
        repo.Write("changed.txt", "2\n").Write("a[1].txt", "n\n").Write("with space.txt", "n\n");

        await service.StageAsync(await OpenAsync(), ["gone.txt", "changed.txt", "a[1].txt", "with space.txt"], CancellationToken.None);

        Assert.Equal(["A  a[1].txt", "A  with space.txt", "D  gone.txt", "M  changed.txt"], StatusLines());
    }

    [Fact]
    public async Task Stage_treats_brackets_literally_and_leaves_the_file_a_glob_would_match()
    {
        repo.CommitFile("base.txt", "b\n", "first");
        repo.Write("a[1].txt", "n\n").Write("a1.txt", "n\n");

        await service.StageAsync(await OpenAsync(), ["a[1].txt"], CancellationToken.None);

        Assert.Equal(["?? a1.txt", "A  a[1].txt"], StatusLines());
    }

    [Fact]
    public async Task Stage_treats_paths_literally_and_does_not_expand_wildcards()
    {
        repo.Write("one.txt", "1\n").Write("two.txt", "2\n");

        RepoContext ctx = await OpenAsync();

        await Assert.ThrowsAsync<cGitDiff.Core.Git.GitError>(() => service.StageAsync(ctx, ["*.txt"], CancellationToken.None));

        Assert.DoesNotContain(StatusLines(), line => line.StartsWith('A'));
    }

    [Fact]
    public async Task Stage_takes_thousands_of_paths_through_stdin()
    {
        repo.CommitFile("base.txt", "b\n", "first");
        string[] paths = [.. Enumerable.Range(0, ManyPaths).Select(i => $"generated/folder{i % 40}/a-rather-long-file-name-to-fill-the-command-line-{i}.txt")];

        foreach (string path in paths)
        {
            repo.Write(path, "x\n");
        }

        await service.StageAsync(await OpenAsync(), paths, CancellationToken.None);

        Assert.Equal(ManyPaths, StatusLines().Count(line => line.StartsWith("A  ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Stage_with_no_paths_does_nothing()
    {
        repo.CommitFile("base.txt", "b\n", "first");

        await service.StageAsync(await OpenAsync(), [], CancellationToken.None);

        Assert.Empty(StatusLines());
    }

    [Fact]
    public async Task Stage_rejects_an_empty_path()
    {
        RepoContext ctx = await OpenAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => service.StageAsync(ctx, [string.Empty], CancellationToken.None));
    }

    [Fact]
    public async Task Unstage_moves_staged_paths_back_to_unstaged()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.Write("a.txt", "2\n").Write("new.txt", "n\n");
        repo.Git("add", "-A");

        await service.UnstageAsync(await OpenAsync(), ["a.txt", "new.txt"], CancellationToken.None);

        Assert.Equal([" M a.txt", "?? new.txt"], StatusLines());
    }

    [Fact]
    public async Task Unstage_works_before_the_first_commit()
    {
        repo.Write("first.txt", "1\n").Write("second.txt", "2\n");
        repo.Git("add", "-A");

        await service.UnstageAsync(await OpenAsync(), ["first.txt"], CancellationToken.None);

        Assert.Equal(["?? first.txt", "A  second.txt"], StatusLines());
    }

    [Fact]
    public async Task Unstage_of_a_rename_needs_both_paths_to_restore_the_old_file()
    {
        repo.CommitFile("old.txt", "same\ncontent\nhere\n", "first");
        repo.Rename("old.txt", "new.txt");

        await service.UnstageAsync(await OpenAsync(), ["old.txt", "new.txt"], CancellationToken.None);

        Assert.Equal([" D old.txt", "?? new.txt"], StatusLines());
    }

    [Fact]
    public async Task StageAll_stages_every_change_including_untracked_files()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.Write("a.txt", "2\n").Write("sub/new.txt", "n\n");

        await service.StageAllAsync(await OpenAsync(), CancellationToken.None);

        Assert.Equal(["A  sub/new.txt", "M  a.txt"], StatusLines());
    }

    [Fact]
    public async Task UnstageAll_unstages_everything()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.Write("a.txt", "2\n").Write("new.txt", "n\n");
        repo.Git("add", "-A");

        await service.UnstageAllAsync(await OpenAsync(), CancellationToken.None);

        Assert.Equal([" M a.txt", "?? new.txt"], StatusLines());
    }

    [Fact]
    public async Task UnstageAll_leaves_conflicted_paths_unmerged()
    {
        repo.CreateMergeConflict("c.txt", "side");
        repo.Write("other.txt", "o\n");
        repo.Git("add", "other.txt");

        await service.UnstageAllAsync(await OpenAsync(), CancellationToken.None);

        Assert.Equal(["?? other.txt", "UU c.txt"], StatusLines());
    }

    [Fact]
    public async Task UnstageAll_works_before_the_first_commit()
    {
        repo.Write("first.txt", "1\n");
        repo.Git("add", "-A");

        await service.UnstageAllAsync(await OpenAsync(), CancellationToken.None);

        Assert.Equal(["?? first.txt"], StatusLines());
    }

    [Fact]
    public async Task Discard_restores_tracked_files_and_deletes_untracked_ones()
    {
        repo.Write("changed.txt", "1\n").Write("deleted.txt", "d\n").Write("keep.txt", "k\n");
        repo.Commit("first");
        repo.Write("changed.txt", "2\n").Write("keep.txt", "k2\n").Write("new[1].txt", "n\n");
        repo.Delete("deleted.txt");

        await service.DiscardAsync(await OpenAsync(), ["changed.txt", "deleted.txt", "new[1].txt"], CancellationToken.None);

        Assert.Equal([" M keep.txt"], StatusLines());
        Assert.Equal("1\n", ReadFile("changed.txt"));
        Assert.True(File.Exists(Path.Combine(repo.Path, "deleted.txt")));
        Assert.False(File.Exists(Path.Combine(repo.Path, "new[1].txt")));
    }

    [Fact]
    public async Task Discard_keeps_the_staged_version_of_a_file_that_was_edited_again()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.Write("a.txt", "2\n");
        repo.Git("add", "a.txt");
        repo.Write("a.txt", "3\n");

        await service.DiscardAsync(await OpenAsync(), ["a.txt"], CancellationToken.None);

        Assert.Equal("2\n", ReadFile("a.txt"));
        Assert.Equal(["M  a.txt"], StatusLines());
    }

    [Fact]
    public async Task Discard_deletes_an_untracked_folder_given_as_a_path()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.Write("junk/one.txt", "1\n").Write("junk/two.txt", "2\n");

        await service.DiscardAsync(await OpenAsync(), ["junk/"], CancellationToken.None);

        Assert.False(Directory.Exists(Path.Combine(repo.Path, "junk")));
    }

    [Fact]
    public async Task DiscardAllUnstaged_keeps_staged_changes_untracked_files_and_conflicts()
    {
        repo.CommitFile("t.txt", "1\n", "first");
        repo.CreateMergeConflict("c.txt", "side");
        repo.Write("t.txt", "2\n").Write("untracked.txt", "u\n").Write("staged.txt", "s\n");
        repo.Git("add", "staged.txt");

        await service.DiscardAllUnstagedAsync(await OpenAsync(), CancellationToken.None);

        Assert.Equal("1\n", ReadFile("t.txt"));
        Assert.Equal(["?? untracked.txt", "A  staged.txt", "UU c.txt"], StatusLines());
    }

    [Fact]
    public async Task ApplyPatch_to_the_index_stages_a_hunk_and_the_reverse_unstages_it()
    {
        repo.CommitFile("a.txt", "one\ntwo\nthree\n", "first");
        repo.Write("a.txt", "one\nTWO\nthree\n");
        string patch = repo.Git("diff", "--", "a.txt") + "\n";
        RepoContext ctx = await OpenAsync();

        await service.ApplyPatchAsync(ctx, patch, StagingPatchApplyTarget.Index, false, CancellationToken.None);
        Assert.Equal(["M  a.txt"], StatusLines());

        await service.ApplyPatchAsync(ctx, patch, StagingPatchApplyTarget.Index, true, CancellationToken.None);
        Assert.Equal([" M a.txt"], StatusLines());
    }

    [Fact]
    public async Task ApplyPatch_in_reverse_to_the_working_tree_discards_the_change()
    {
        repo.CommitFile("a.txt", "one\ntwo\nthree\n", "first");
        repo.Write("a.txt", "one\nTWO\nthree\n");
        string patch = repo.Git("diff", "--", "a.txt");

        await service.ApplyPatchAsync(await OpenAsync(), patch, StagingPatchApplyTarget.WorkingTree, true, CancellationToken.None);

        Assert.Equal("one\ntwo\nthree\n", ReadFile("a.txt"));
        Assert.Empty(StatusLines());
    }

    [Fact]
    public async Task ApplyPatch_recounts_hunk_lengths_so_a_line_patch_with_a_stale_header_still_applies()
    {
        repo.CommitFile("a.txt", "one\ntwo\nthree\n", "first");
        string patch = "diff --git a/a.txt b/a.txt\n--- a/a.txt\n+++ b/a.txt\n@@ -1,3 +1,9 @@\n one\n-two\n+TWO\n three\n";
        repo.Write("a.txt", "one\nTWO\nthree\n");

        await service.ApplyPatchAsync(await OpenAsync(), patch, StagingPatchApplyTarget.Index, false, CancellationToken.None);

        Assert.Equal(["M  a.txt"], StatusLines());
    }

    [Fact]
    public async Task ApplyPatch_throws_a_git_error_for_a_patch_that_does_not_fit()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        string patch = "diff --git a/a.txt b/a.txt\n--- a/a.txt\n+++ b/a.txt\n@@ -1,1 +1,1 @@\n-nothing like it\n+x\n";
        RepoContext ctx = await OpenAsync();

        await Assert.ThrowsAsync<cGitDiff.Core.Git.GitError>(() => service.ApplyPatchAsync(ctx, patch, StagingPatchApplyTarget.Index, false, CancellationToken.None));
    }

    [Fact]
    public async Task PreviewClean_lists_untracked_files_and_folders_without_deleting_them()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.Write("junk/one.txt", "1\n").Write("loose.txt", "l\n").Write("tést.txt", "t\n");
        RepoContext ctx = await OpenAsync();

        IReadOnlyList<string> paths = await service.PreviewCleanAsync(ctx, new StagingCleanOptions(true, false), CancellationToken.None);

        Assert.Equal(["junk/", "loose.txt", "tést.txt"], paths.Order(StringComparer.Ordinal).ToArray());
        Assert.True(File.Exists(Path.Combine(repo.Path, "loose.txt")));
    }

    [Fact]
    public async Task PreviewClean_skips_ignored_files_unless_asked_for_them()
    {
        repo.CommitFile(".gitignore", "*.log\n", "first");
        repo.Write("debug.log", "l\n").Write("loose.txt", "l\n");
        RepoContext ctx = await OpenAsync();

        IReadOnlyList<string> plain = await service.PreviewCleanAsync(ctx, new StagingCleanOptions(true, false), CancellationToken.None);
        IReadOnlyList<string> withIgnored = await service.PreviewCleanAsync(ctx, new StagingCleanOptions(true, true), CancellationToken.None);

        Assert.Equal(["loose.txt"], plain.ToArray());
        Assert.Equal(["debug.log", "loose.txt"], withIgnored.Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Clean_removes_exactly_the_given_paths()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.Write("junk/one.txt", "1\n").Write("loose.txt", "l\n").Write("spared.txt", "s\n");

        await service.CleanAsync(await OpenAsync(), ["junk/", "loose.txt"], CancellationToken.None);

        Assert.Equal(["?? spared.txt"], StatusLines());
        Assert.False(Directory.Exists(Path.Combine(repo.Path, "junk")));
    }

    [Fact]
    public async Task Clean_with_include_ignored_removes_ignored_files()
    {
        repo.CommitFile(".gitignore", "*.log\n", "first");
        repo.Write("debug.log", "l\n");

        await service.CleanAsync(await OpenAsync(), ["debug.log"], new StagingCleanOptions(true, true), CancellationToken.None);

        Assert.False(File.Exists(Path.Combine(repo.Path, "debug.log")));
    }

    [Fact]
    public async Task Clean_never_removes_tracked_files()
    {
        repo.CommitFile("tracked.txt", "1\n", "first");

        await service.CleanAsync(await OpenAsync(), ["tracked.txt"], CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(repo.Path, "tracked.txt")));
    }

    [Fact]
    public async Task AddIgnorePattern_creates_the_gitignore_and_appends_to_it()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        RepoContext ctx = await OpenAsync();

        await service.AddIgnorePatternAsync(ctx, "*.log", CancellationToken.None);
        await service.AddIgnorePatternAsync(ctx, "build/", CancellationToken.None);

        Assert.Equal("*.log\nbuild/\n", ReadFile(".gitignore"));
    }

    [Fact]
    public async Task AddIgnorePattern_adds_a_missing_line_break_and_skips_duplicates()
    {
        repo.CommitFile(".gitignore", "bin/", "first");
        RepoContext ctx = await OpenAsync();

        await service.AddIgnorePatternAsync(ctx, "obj/", CancellationToken.None);
        await service.AddIgnorePatternAsync(ctx, "obj/", CancellationToken.None);

        Assert.Equal("bin/\nobj/\n", ReadFile(".gitignore"));
    }

    [Fact]
    public async Task AddIgnorePattern_keeps_windows_line_endings()
    {
        repo.CommitFile(".gitignore", "bin/\r\n", "first");

        await service.AddIgnorePatternAsync(await OpenAsync(), "obj/", CancellationToken.None);

        Assert.Equal("bin/\r\nobj/\r\n", ReadFile(".gitignore"));
    }

    [Fact]
    public async Task AddIgnorePattern_to_info_exclude_writes_in_the_common_dir_and_hides_the_file()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        repo.Write("private.txt", "p\n");

        await service.AddIgnorePatternAsync(await OpenAsync(), "private.txt", StagingIgnoreTarget.InfoExclude, CancellationToken.None);

        Assert.EndsWith("private.txt\n", File.ReadAllText(Path.Combine(repo.Path, ".git", "info", "exclude")));
        Assert.Empty(StatusLines());
    }

    [Fact]
    public async Task AddIgnorePattern_rejects_an_empty_pattern()
    {
        RepoContext ctx = await OpenAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => service.AddIgnorePatternAsync(ctx, "  ", CancellationToken.None));
    }

    private Task<RepoContext> OpenAsync()
    {
        return context.OpenAsync(repo.Path);
    }

    private string ReadFile(string relativePath)
    {
        return File.ReadAllText(Path.Combine(repo.Path, relativePath));
    }

    private string[] StatusLines()
    {
        string text = repo.Git("status", "--porcelain=v1", "-z", "--untracked-files=all");
        return [.. text.Split('\0', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)];
    }
}
