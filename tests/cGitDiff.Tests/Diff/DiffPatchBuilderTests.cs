using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Diff;

/// <summary>Every patch the builder makes is applied by the real `git apply` in a temp repository.</summary>
public sealed class DiffPatchBuilderTests : IDisposable
{
    private const string Cached = "--cached";
    private const string Reverse = "-R";
    private const string Check = "--check";

    private readonly TempRepo repo = TempRepo.Init();
    private readonly DiffService service = DiffTestKit.CreateService();

    public void Dispose()
    {
        repo.Dispose();
    }

    private static string Numbered(int count, Func<int, string> line)
    {
        return string.Concat(Enumerable.Range(1, count).Select(i => line(i) + "\n"));
    }

    private static string Plain(int i)
    {
        return $"line {i}";
    }

    private async Task<DiffFile> DiffAsync(DiffTarget target, string path)
    {
        RepoContext context = await DiffTestKit.OpenAsync(repo);
        return await service.GetFileDiffAsync(context, target, path, DiffOptions.Standard, CancellationToken.None);
    }

    private static DiffTarget Unstaged => new DiffTarget.WorkingTreeVsIndex();

    private static DiffTarget Staged => new DiffTarget.IndexVsHead();

    private string IndexText(string path)
    {
        return repo.TryGit("show", ":" + path).StdoutText;
    }

    private string DiskText(string path)
    {
        return File.ReadAllText(System.IO.Path.Combine(repo.Path, path), new UTF8Encoding(false));
    }

    private void ApplyOk(string patch, params string[] options)
    {
        GitResult result = DiffTestKit.Apply(repo, patch, options);
        Assert.True(result.ExitCode == 0, $"git apply {string.Join(' ', options)} failed: {result.Stderr}\n{patch}");
    }

    private void ChangeLines30(Func<int, string> change)
    {
        repo.CommitFile("f.txt", Numbered(30, Plain), "base");
        repo.Write("f.txt", Numbered(30, change));
    }

    [Fact]
    public async Task Staging_one_hunk_of_two_changes_only_that_hunk_in_the_index()
    {
        ChangeLines30(i => i is 3 or 28 ? $"CHANGED {i}" : Plain(i));
        DiffFile file = await DiffAsync(Unstaged, "f.txt");
        Assert.Equal(2, file.Hunks.Length);

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 1, false), Cached);

        Assert.Equal(Numbered(30, i => i == 28 ? "CHANGED 28" : Plain(i)), IndexText("f.txt"));
    }

    [Fact]
    public async Task Staging_selected_added_lines_leaves_the_other_added_lines_out()
    {
        repo.CommitFile("f.txt", Numbered(10, Plain), "base");
        repo.Write("f.txt", "line 1\nline 2\nnew a\nnew b\nnew c\n" + Numbered(8, i => Plain(i + 2)));
        DiffFile file = await DiffAsync(Unstaged, "f.txt");
        int newB = Array.FindIndex(file.Hunks[0].Lines, l => l.Text == "new b");

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(newB), false), Cached);

        Assert.Equal("line 1\nline 2\nnew b\n" + Numbered(8, i => Plain(i + 2)), IndexText("f.txt"));
    }

    [Fact]
    public async Task Staging_selected_removed_lines_keeps_the_unselected_removed_lines()
    {
        repo.CommitFile("f.txt", Numbered(10, Plain), "base");
        repo.Write("f.txt", Numbered(10, Plain).Replace("line 4\nline 5\nline 6\n", string.Empty, StringComparison.Ordinal));
        DiffFile file = await DiffAsync(Unstaged, "f.txt");
        int line5 = Array.FindIndex(file.Hunks[0].Lines, l => l.Text == "line 5");

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(line5), false), Cached);

        Assert.Equal(Numbered(10, Plain).Replace("line 5\n", string.Empty, StringComparison.Ordinal), IndexText("f.txt"));
    }

    [Fact]
    public async Task Staging_one_line_of_a_changed_pair_keeps_the_old_line_as_context_or_drops_the_new()
    {
        repo.CommitFile("f.txt", Numbered(10, Plain), "base");
        repo.Write("f.txt", Numbered(10, i => i == 5 ? "line five" : Plain(i)));
        DiffFile file = await DiffAsync(Unstaged, "f.txt");
        int added = Array.FindIndex(file.Hunks[0].Lines, l => l.Kind == DiffLineKind.Added);

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(added), false), Cached);

        Assert.Equal(Numbered(10, i => i == 5 ? "line 5\nline five" : Plain(i)), IndexText("f.txt"));
    }

    [Fact]
    public async Task Unstaging_a_hunk_puts_that_hunk_back_in_the_index_and_leaves_the_other_staged()
    {
        ChangeLines30(i => i is 3 or 28 ? $"CHANGED {i}" : Plain(i));
        repo.Git("add", "f.txt");
        DiffFile file = await DiffAsync(Staged, "f.txt");

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 0, true), Cached, Reverse);

        Assert.Equal(Numbered(30, i => i == 28 ? "CHANGED 28" : Plain(i)), IndexText("f.txt"));
    }

    [Fact]
    public async Task Unstaging_selected_lines_keeps_the_unselected_added_lines_staged()
    {
        repo.CommitFile("f.txt", Numbered(10, Plain), "base");
        repo.Write("f.txt", "line 1\nline 2\nnew a\nnew b\nnew c\n" + Numbered(8, i => Plain(i + 2)));
        repo.Git("add", "f.txt");
        DiffFile file = await DiffAsync(Staged, "f.txt");
        int newA = Array.FindIndex(file.Hunks[0].Lines, l => l.Text == "new a");

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(newA), true), Cached, Reverse);

        Assert.Equal("line 1\nline 2\nnew b\nnew c\n" + Numbered(8, i => Plain(i + 2)), IndexText("f.txt"));
    }

    [Fact]
    public async Task Discarding_a_hunk_reverts_only_that_hunk_on_disk()
    {
        ChangeLines30(i => i is 3 or 28 ? $"CHANGED {i}" : Plain(i));
        DiffFile file = await DiffAsync(Unstaged, "f.txt");

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 0, true), Reverse);

        Assert.Equal(Numbered(30, i => i == 28 ? "CHANGED 28" : Plain(i)), DiskText("f.txt"));
    }

    [Fact]
    public async Task Discarding_selected_lines_reverts_only_those_lines_on_disk()
    {
        repo.CommitFile("f.txt", Numbered(10, Plain), "base");
        repo.Write("f.txt", "line 1\nline 2\nnew a\nnew b\n" + Numbered(8, i => Plain(i + 2)).Replace("line 6\n", string.Empty, StringComparison.Ordinal));
        DiffFile file = await DiffAsync(Unstaged, "f.txt");
        int newA = Array.FindIndex(file.Hunks[0].Lines, l => l.Text == "new a");
        int line6 = Array.FindIndex(file.Hunks[0].Lines, l => l is { Kind: DiffLineKind.Removed, Text: "line 6" });

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(newA, line6), true), Reverse);

        Assert.Equal("line 1\nline 2\nnew b\n" + Numbered(8, i => Plain(i + 2)), DiskText("f.txt"));
    }

    [Fact]
    public async Task An_untracked_file_can_be_staged_whole_or_by_selected_lines()
    {
        repo.CommitFile("keep.txt", "k\n", "base");
        repo.Write("new.txt", "one\ntwo\nthree\n");
        DiffFile file = await DiffAsync(Unstaged, "new.txt");
        Assert.Equal(DiffFileChangeStatus.Added, file.Status);

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(0), false), Cached);

        Assert.Equal("one\n", IndexText("new.txt"));
    }

    [Fact]
    public async Task A_whole_new_file_hunk_creates_the_file_in_the_index()
    {
        repo.CommitFile("keep.txt", "k\n", "base");
        repo.Write("new.txt", "one\ntwo\n");
        DiffFile file = await DiffAsync(Unstaged, "new.txt");

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 0, false), Cached);

        Assert.Equal("one\ntwo\n", IndexText("new.txt"));
    }

    [Fact]
    public async Task Unstaging_part_of_a_new_file_keeps_the_unselected_lines_staged()
    {
        repo.CommitFile("keep.txt", "k\n", "base");
        repo.Write("new.txt", "one\ntwo\nthree\n");
        repo.Git("add", "new.txt");
        DiffFile file = await DiffAsync(Staged, "new.txt");

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(0, 2), true), Cached, Reverse);

        Assert.Equal("two\n", IndexText("new.txt"));
    }

    [Fact]
    public async Task Unstaging_every_line_of_a_new_file_removes_it_from_the_index()
    {
        repo.CommitFile("keep.txt", "k\n", "base");
        repo.Write("new.txt", "one\ntwo\n");
        repo.Git("add", "new.txt");
        DiffFile file = await DiffAsync(Staged, "new.txt");

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 0, true), Cached, Reverse);

        Assert.False(repo.TryGit("ls-files", "--error-unmatch", "new.txt").ExitCode == 0);
    }

    [Fact]
    public async Task Staging_a_deleted_file_hunk_removes_it_from_the_index()
    {
        repo.CommitFile("gone.txt", "one\ntwo\n", "base");
        repo.Delete("gone.txt");
        DiffFile file = await DiffAsync(Unstaged, "gone.txt");
        Assert.Equal(DiffFileChangeStatus.Deleted, file.Status);

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 0, false), Cached);

        Assert.False(repo.TryGit("ls-files", "--error-unmatch", "gone.txt").ExitCode == 0);
    }

    [Fact]
    public async Task Staging_some_lines_of_a_deleted_file_keeps_the_rest_in_the_index()
    {
        repo.CommitFile("gone.txt", "one\ntwo\nthree\n", "base");
        repo.Delete("gone.txt");
        DiffFile file = await DiffAsync(Unstaged, "gone.txt");

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(0, 1), false), Cached);

        Assert.Equal("three\n", IndexText("gone.txt"));
    }

    [Fact]
    public async Task Discarding_a_deleted_file_restores_it_on_disk()
    {
        repo.CommitFile("gone.txt", "one\ntwo\n", "base");
        repo.Delete("gone.txt");
        DiffFile file = await DiffAsync(Unstaged, "gone.txt");

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 0, true), Reverse);

        Assert.Equal("one\ntwo\n", DiskText("gone.txt"));
    }

    [Fact]
    public async Task A_file_without_a_final_newline_can_get_a_hunk_staged()
    {
        repo.CommitFile("ne.txt", "one\ntwo", "base");
        repo.Write("ne.txt", "one\ntwo\nthree");
        DiffFile file = await DiffAsync(Unstaged, "ne.txt");
        Assert.Contains(file.Hunks[0].Lines, l => l.Kind == DiffLineKind.NoNewline);

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 0, false), Cached);

        Assert.Equal("one\ntwo\nthree", IndexText("ne.txt"));
    }

    [Fact]
    public async Task A_change_before_a_missing_final_newline_can_be_staged_by_line()
    {
        repo.CommitFile("ne.txt", "one\ntwo\nthree\nfour\nfive\nsix\nseven\neight\nnine\nten", "base");
        repo.Write("ne.txt", "ONE\ntwo\nthree\nfour\nfive\nsix\nseven\neight\nnine\nten");
        DiffFile file = await DiffAsync(Unstaged, "ne.txt");
        int added = Array.FindIndex(file.Hunks[0].Lines, l => l.Kind == DiffLineKind.Added);

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(added), false), Cached);

        Assert.Equal("one\nONE\ntwo\nthree\nfour\nfive\nsix\nseven\neight\nnine\nten", IndexText("ne.txt"));
    }

    [Fact]
    public async Task A_crlf_file_keeps_its_line_endings_when_a_line_is_staged()
    {
        repo.CommitFile("crlf.txt", "a\r\nb\r\nc\r\nd\r\ne\r\n", "base");
        repo.Write("crlf.txt", "a\r\nB\r\nc\r\nd\r\nE\r\n");
        DiffFile file = await DiffAsync(Unstaged, "crlf.txt");
        int addedE = Array.FindIndex(file.Hunks[0].Lines, l => l.DisplayText == "E");
        int removedE = Array.FindIndex(file.Hunks[0].Lines, l => l is { Kind: DiffLineKind.Removed } && l.DisplayText == "e");

        ApplyOk(DiffPatchBuilder.BuildLinePatch(file, 0, DiffTestKit.Select(addedE, removedE), false), Cached);

        Assert.Equal("a\r\nb\r\nc\r\nd\r\nE\r\n", IndexText("crlf.txt"));
    }

    [Fact]
    public async Task A_crlf_hunk_can_be_discarded()
    {
        repo.CommitFile("crlf.txt", "a\r\nb\r\nc\r\n", "base");
        repo.Write("crlf.txt", "a\r\nB\r\nc\r\n");
        DiffFile file = await DiffAsync(Unstaged, "crlf.txt");

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 0, true), Reverse);

        Assert.Equal("a\r\nb\r\nc\r\n", File.ReadAllText(System.IO.Path.Combine(repo.Path, "crlf.txt"), new UTF8Encoding(false)));
    }

    [Fact]
    public async Task A_hunk_of_a_staged_rename_can_be_unstaged_without_undoing_the_rename()
    {
        string original = Numbered(20, Plain);
        repo.CommitFile("old name.txt", original, "base");
        repo.Rename("old name.txt", "new name.txt");
        repo.Write("new name.txt", Numbered(20, i => i == 10 ? "CHANGED" : Plain(i)));
        repo.Git("add", "-A");
        RepoContext context = await DiffTestKit.OpenAsync(repo);
        DiffFile file = await service.GetFileDiffAsync(context, Staged, "new name.txt", "old name.txt", DiffOptions.Standard, CancellationToken.None);
        Assert.Equal(DiffFileChangeStatus.Renamed, file.Status);

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 0, true), Cached, Reverse);

        Assert.Equal(original, IndexText("new name.txt"));
        Assert.Contains("R", repo.Git("status", "--porcelain", "-M").Split('\n')[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_name_with_spaces_and_unicode_works_in_hunk_patches()
    {
        repo.CommitFile("dir one/müsli file.txt", Numbered(10, Plain), "base");
        repo.Write("dir one/müsli file.txt", Numbered(10, i => i == 5 ? "CHANGED" : Plain(i)));
        DiffFile file = await DiffAsync(Unstaged, "dir one/müsli file.txt");

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 0, false), Cached);

        Assert.Equal(Numbered(10, i => i == 5 ? "CHANGED" : Plain(i)), IndexText("dir one/müsli file.txt"));
    }

    [Fact]
    public async Task A_second_hunk_still_applies_after_the_first_was_staged()
    {
        ChangeLines30(i => i is 3 or 28 ? $"CHANGED {i}" : Plain(i));
        DiffFile file = await DiffAsync(Unstaged, "f.txt");
        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 0, false), Cached);

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 1, false), Cached);

        Assert.Equal(Numbered(30, i => i is 3 or 28 ? $"CHANGED {i}" : Plain(i)), IndexText("f.txt"));
    }

    [Fact]
    public async Task A_repeated_context_does_not_move_a_patch_to_the_wrong_place()
    {
        string block = "same\nsame\nsame\nsame\nsame\nsame\nsame\n";
        repo.CommitFile("r.txt", block + "x\n" + block + "y\n" + block, "base");
        repo.Write("r.txt", block + "x\n" + block + "Y\n" + block);
        DiffFile file = await DiffAsync(Unstaged, "r.txt");

        ApplyOk(DiffPatchBuilder.BuildHunkPatch(file, 0, false), Cached);

        Assert.Equal(block + "x\n" + block + "Y\n" + block, IndexText("r.txt"));
    }

    [Fact]
    public async Task The_whole_file_patch_checks_against_the_old_side()
    {
        ChangeLines30(i => i is 3 or 28 ? $"CHANGED {i}" : Plain(i));
        DiffFile file = await DiffAsync(Unstaged, "f.txt");

        ApplyOk(DiffPatchBuilder.BuildFilePatch(file), Check, Cached);
    }

    [Fact]
    public async Task The_whole_file_patch_of_a_rename_checks_in_reverse_on_the_new_side()
    {
        repo.CommitFile("a.txt", Numbered(20, Plain), "base");
        repo.Rename("a.txt", "b.txt");
        repo.Write("b.txt", Numbered(20, i => i == 3 ? "CHANGED" : Plain(i)));
        repo.Git("add", "-A");
        RepoContext context = await DiffTestKit.OpenAsync(repo);
        DiffFile file = await service.GetFileDiffAsync(context, Staged, "b.txt", "a.txt", DiffOptions.Standard, CancellationToken.None);

        ApplyOk(DiffPatchBuilder.BuildFilePatch(file), Check, Cached, Reverse);
    }

    [Fact]
    public async Task Nothing_selected_is_refused()
    {
        ChangeLines30(i => i == 3 ? "CHANGED" : Plain(i));
        DiffFile file = await DiffAsync(Unstaged, "f.txt");

        Assert.Throws<InvalidOperationException>(() => DiffPatchBuilder.BuildLinePatch(file, 0, new HashSet<int>(), false));
    }

    [Fact]
    public async Task A_hunk_index_out_of_range_is_refused()
    {
        ChangeLines30(i => i == 3 ? "CHANGED" : Plain(i));
        DiffFile file = await DiffAsync(Unstaged, "f.txt");

        Assert.Throws<ArgumentOutOfRangeException>(() => DiffPatchBuilder.BuildHunkPatch(file, 5, false));
    }

    [Fact]
    public void A_binary_or_invalid_file_cannot_be_patched_by_hunk()
    {
        var binary = new DiffFile("b.bin", null, DiffFileChangeStatus.Modified, null, null, true, false, false, false, null, null, string.Empty, []);
        var invalid = new DiffFile("t.txt", null, DiffFileChangeStatus.Modified, null, null, false, false, false, false, null, null, string.Empty, [new DiffHunk(1, 1, 1, 1, string.Empty, [new DiffLine(DiffLineKind.Added, 0, 1, "x")])]) { HasInvalidEncoding = true };

        Assert.Throws<InvalidOperationException>(() => DiffPatchBuilder.BuildHunkPatch(binary, 0, false));
        Assert.Throws<InvalidOperationException>(() => DiffPatchBuilder.BuildHunkPatch(invalid, 0, false));
    }
}
