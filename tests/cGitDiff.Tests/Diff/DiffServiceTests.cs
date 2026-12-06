using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Diff;

/// <summary>Drives the real diff service against temp repositories with the isolated git configuration.</summary>
public sealed class DiffServiceTests : IDisposable
{
    private static readonly DiffOptions Standard = DiffOptions.Standard;

    private readonly TempRepo repo = TempRepo.Init();
    private readonly DiffService service = DiffTestKit.CreateService();

    public void Dispose()
    {
        repo.Dispose();
    }

    private async Task<IReadOnlyList<DiffFileChange>> ChangesAsync(DiffTarget target)
    {
        RepoContext context = await DiffTestKit.OpenAsync(repo);
        return await service.GetChangesAsync(context, target, CancellationToken.None);
    }

    private async Task<DiffFile> FileAsync(DiffTarget target, string path)
    {
        return await FileAsync(target, path, Standard);
    }

    private async Task<DiffFile> FileAsync(DiffTarget target, string path, DiffOptions options)
    {
        RepoContext context = await DiffTestKit.OpenAsync(repo);
        return await service.GetFileDiffAsync(context, target, path, options, CancellationToken.None);
    }

    private static string Numbered(int count, Func<int, string> line)
    {
        return string.Concat(Enumerable.Range(1, count).Select(i => line(i) + "\n"));
    }

    [Fact]
    public async Task The_working_tree_change_list_has_status_and_line_counts_without_a_process_per_file()
    {
        repo.CommitFile("a.txt", "1\n2\n3\n", "base");
        repo.CommitFile("b.txt", "x\n", "second");
        repo.Write("a.txt", "1\nTWO\n3\n4\n");
        repo.Delete("b.txt");

        IReadOnlyList<DiffFileChange> changes = await ChangesAsync(new DiffTarget.WorkingTreeVsIndex());

        Assert.Equal(["a.txt", "b.txt"], changes.Select(c => c.Path));
        Assert.Equal((DiffFileChangeStatus.Modified, 2, 1), (changes[0].Status, changes[0].Additions, changes[0].Deletions));
        Assert.Equal((DiffFileChangeStatus.Deleted, 0, 1), (changes[1].Status, changes[1].Additions, changes[1].Deletions));
    }

    [Fact]
    public async Task The_staged_change_list_shows_a_rename_with_both_paths_and_no_binary_sizes_for_text()
    {
        repo.CommitFile("old name.txt", Numbered(20, i => $"line {i}"), "base");
        repo.Rename("old name.txt", "new name.txt");
        repo.Write("added.txt", "x\n");
        repo.Git("add", "-A");

        IReadOnlyList<DiffFileChange> changes = await ChangesAsync(new DiffTarget.IndexVsHead());

        DiffFileChange rename = Assert.Single(changes, c => c.Status == DiffFileChangeStatus.Renamed);
        Assert.Equal(("new name.txt", "old name.txt"), (rename.Path, rename.OldPath));
        Assert.Equal((0, 0), (rename.Additions, rename.Deletions));
        Assert.All(changes, c => Assert.Null(c.OldSize));
    }

    [Fact]
    public async Task A_binary_change_has_no_line_counts_and_both_sizes()
    {
        repo.CommitFile("data.bin", "ab\0cd", "base");
        repo.Write("data.bin", "abc\0defg");

        DiffFileChange change = Assert.Single(await ChangesAsync(new DiffTarget.WorkingTreeVsIndex()));

        Assert.True(change.IsBinary);
        Assert.Null(change.Additions);
        Assert.Equal((5L, 8L), (change.OldSize, change.NewSize));
    }

    [Fact]
    public async Task A_commit_change_list_has_binary_sizes_from_the_object_database()
    {
        repo.CommitFile("data.bin", "ab\0cd", "base");
        GitObjectId second = repo.CommitFile("data.bin", "abc\0defg", "second");

        DiffFileChange change = Assert.Single(await ChangesAsync(new DiffTarget.CommitVsFirstParent(second)));

        Assert.Equal((5L, 8L), (change.OldSize, change.NewSize));
    }

    [Fact]
    public async Task A_root_commit_is_diffed_against_the_empty_tree()
    {
        GitObjectId root = repo.CommitFile("a.txt", "one\n", "root");

        IReadOnlyList<DiffFileChange> changes = await ChangesAsync(new DiffTarget.CommitVsFirstParent(root));
        DiffFile file = await FileAsync(new DiffTarget.CommitVsFirstParent(root), "a.txt");

        Assert.Equal(DiffFileChangeStatus.Added, Assert.Single(changes).Status);
        Assert.Equal(DiffFileChangeStatus.Added, file.Status);
        Assert.Equal("one", Assert.Single(file.Hunks[0].Lines).Text);
    }

    [Fact]
    public async Task A_merge_commit_can_be_diffed_against_either_parent()
    {
        repo.CommitFile("base.txt", "b\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile("side.txt", "s\n", "side");
        repo.Checkout("main");
        repo.CommitFile("main.txt", "m\n", "main");
        repo.Merge("side", true);
        GitObjectId merge = repo.Head;

        IReadOnlyList<DiffFileChange> first = await ChangesAsync(new DiffTarget.CommitVsParent(merge, 1));
        IReadOnlyList<DiffFileChange> second = await ChangesAsync(new DiffTarget.CommitVsParent(merge, 2));

        Assert.Equal(["side.txt"], first.Select(c => c.Path));
        Assert.Equal(["main.txt"], second.Select(c => c.Path));
    }

    [Fact]
    public async Task Two_dot_and_three_dot_ranges_differ_by_the_merge_base()
    {
        repo.CommitFile("base.txt", "b\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile("side.txt", "s\n", "side");
        repo.Checkout("main");
        repo.CommitFile("main.txt", "m\n", "main");

        IReadOnlyList<DiffFileChange> twoDot = await ChangesAsync(new DiffTarget.CommitRange("main", "side", false));
        IReadOnlyList<DiffFileChange> threeDot = await ChangesAsync(new DiffTarget.CommitRange("main", "side", true));

        Assert.Equal(["main.txt", "side.txt"], twoDot.Select(c => c.Path).Order());
        Assert.Equal(["side.txt"], threeDot.Select(c => c.Path));
    }

    [Fact]
    public async Task A_commit_against_the_working_tree_includes_uncommitted_edits()
    {
        GitObjectId first = repo.CommitFile("a.txt", "1\n", "one");
        repo.CommitFile("a.txt", "2\n", "two");
        repo.Write("a.txt", "3\n");

        DiffFileChange change = Assert.Single(await ChangesAsync(new DiffTarget.CommitVsWorkingTree(first.ToString())));

        Assert.Equal("a.txt", change.Path);
    }

    [Fact]
    public async Task A_stash_entry_lists_what_it_holds()
    {
        repo.CommitFile("a.txt", "1\n", "one");
        repo.Write("a.txt", "stashed\n");
        repo.Stash("work");

        DiffFileChange change = Assert.Single(await ChangesAsync(new DiffTarget.StashChanges(0)));
        DiffFile file = await FileAsync(new DiffTarget.StashChanges(0), "a.txt");

        Assert.Equal("a.txt", change.Path);
        Assert.Equal(["1", "stashed"], file.Hunks[0].Lines.Select(l => l.Text));
    }

    [Fact]
    public async Task A_modified_file_has_numbered_hunk_lines()
    {
        repo.CommitFile("a.txt", Numbered(10, i => $"line {i}"), "base");
        repo.Write("a.txt", Numbered(10, i => i == 5 ? "five" : $"line {i}"));

        DiffFile file = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "a.txt");

        DiffHunk hunk = Assert.Single(file.Hunks);
        Assert.Equal((2, 7, 2, 7), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount));
        Assert.Equal(DiffFileChangeStatus.Modified, file.Status);
        Assert.False(file.IsBinary);
    }

    [Fact]
    public async Task An_untracked_file_is_shown_as_all_added_and_an_empty_one_as_added_without_hunks()
    {
        repo.CommitFile("keep.txt", "k\n", "base");
        repo.Write("new.txt", "one\ntwo\n");
        repo.Write("empty.txt", string.Empty);

        DiffFile filled = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "new.txt");
        DiffFile empty = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "empty.txt");

        Assert.Equal(DiffFileChangeStatus.Added, filled.Status);
        Assert.Equal(["one", "two"], filled.Hunks.Single().Lines.Select(l => l.Text));
        Assert.Equal(DiffFileChangeStatus.Added, empty.Status);
        Assert.Empty(empty.Hunks);
    }

    [Fact]
    public async Task An_unchanged_tracked_file_has_no_hunks_and_is_not_taken_for_untracked()
    {
        repo.CommitFile("a.txt", "1\n", "base");

        DiffFile file = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "a.txt");

        Assert.Empty(file.Hunks);
        Assert.NotEqual(DiffFileChangeStatus.Added, file.Status);
    }

    [Fact]
    public async Task A_binary_file_diff_has_both_sizes_and_no_hunks()
    {
        repo.CommitFile("data.bin", "ab\0cd", "base");
        repo.Write("data.bin", "abc\0defg");

        DiffFile working = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "data.bin");
        repo.Git("add", "data.bin");
        DiffFile staged = await FileAsync(new DiffTarget.IndexVsHead(), "data.bin");

        Assert.True(working.IsBinary);
        Assert.Equal((5L, 8L), (working.OldSize, working.NewSize));
        Assert.Equal((5L, 8L), (staged.OldSize, staged.NewSize));
        Assert.Empty(staged.Hunks);
    }

    [Fact]
    public async Task An_untracked_binary_file_has_only_a_new_size()
    {
        repo.CommitFile("keep.txt", "k\n", "base");
        repo.Write("new.bin", "a\0b");

        DiffFile file = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "new.bin");

        Assert.True(file.IsBinary);
        Assert.Equal((null, 3L), (file.OldSize, file.NewSize));
    }

    [Fact]
    public async Task Context_lines_follow_the_option_and_full_file_context_shows_everything()
    {
        repo.CommitFile("a.txt", Numbered(40, i => $"line {i}"), "base");
        repo.Write("a.txt", Numbered(40, i => i == 20 ? "twenty" : $"line {i}"));

        DiffFile narrow = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "a.txt", new DiffOptions(1, DiffWhitespaceMode.Show));
        DiffFile wide = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "a.txt", new DiffOptions(10, DiffWhitespaceMode.Show));
        DiffFile full = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "a.txt", new DiffOptions(DiffOptions.FullFileContext, DiffWhitespaceMode.Show));

        Assert.Equal(4, narrow.Hunks[0].Lines.Length);
        Assert.Equal(22, wide.Hunks[0].Lines.Length);
        Assert.Equal(41, full.Hunks[0].Lines.Length);
        Assert.Equal((1, 40), (full.Hunks[0].OldStart, full.Hunks[0].OldCount));
    }

    [Fact]
    public async Task Whitespace_modes_hide_whitespace_only_changes()
    {
        repo.CommitFile("a.txt", "a\n  b\nc d\n", "base");
        repo.Write("a.txt", "a\n    b\ncd\n");

        DiffFile shown = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "a.txt");
        DiffFile changes = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "a.txt", new DiffOptions(3, DiffWhitespaceMode.IgnoreChanges));
        DiffFile all = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "a.txt", new DiffOptions(3, DiffWhitespaceMode.IgnoreAll));

        Assert.NotEmpty(shown.Hunks);
        Assert.Contains(changes.Hunks.SelectMany(h => h.Lines), l => l.Text == "cd");
        Assert.DoesNotContain(changes.Hunks.SelectMany(h => h.Lines), l => l.Kind != DiffLineKind.Context && l.Text.Trim() == "b");
        Assert.Empty(all.Hunks);
    }

    [Fact]
    public async Task A_line_ending_only_change_sets_the_banner_flag()
    {
        repo.CommitFile("a.txt", "one\ntwo\n", "base");
        repo.Write("a.txt", "one\r\ntwo\r\n");

        DiffFile file = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "a.txt");

        Assert.True(file.IsEolOnly);
    }

    [Fact]
    public async Task A_file_mode_only_change_has_both_modes_and_no_hunks()
    {
        repo.CommitFile("run.sh", "echo\n", "base");
        repo.Git("update-index", "--chmod=+x", "run.sh");

        DiffFile file = await FileAsync(new DiffTarget.IndexVsHead(), "run.sh");

        Assert.True(file.IsModeChanged);
        Assert.Equal(("100644", "100755"), (file.OldMode, file.NewMode));
        Assert.Empty(file.Hunks);
    }

    [Fact]
    public async Task A_renamed_file_is_found_when_the_old_path_is_given_and_added_when_it_is_not()
    {
        repo.CommitFile("old.txt", Numbered(20, i => $"line {i}"), "base");
        repo.Rename("old.txt", "new.txt");
        repo.Write("new.txt", Numbered(20, i => i == 3 ? "three" : $"line {i}"));
        repo.Git("add", "-A");
        RepoContext context = await DiffTestKit.OpenAsync(repo);

        DiffFile renamed = await service.GetFileDiffAsync(context, new DiffTarget.IndexVsHead(), "new.txt", "old.txt", Standard, CancellationToken.None);
        DiffFile plain = await service.GetFileDiffAsync(context, new DiffTarget.IndexVsHead(), "new.txt", Standard, CancellationToken.None);

        Assert.Equal((DiffFileChangeStatus.Renamed, "old.txt"), (renamed.Status, renamed.OldPath));
        Assert.Equal(2, renamed.Hunks[0].Lines.Count(l => l.Kind is DiffLineKind.Added or DiffLineKind.Removed));
        Assert.Equal(DiffFileChangeStatus.Added, plain.Status);
    }

    [Fact]
    public async Task A_name_with_spaces_and_non_ascii_letters_round_trips()
    {
        repo.CommitFile("dir one/müsli file.txt", "a\n", "base");
        repo.Write("dir one/müsli file.txt", "b\n");

        DiffFile file = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "dir one/müsli file.txt");

        Assert.Equal("dir one/müsli file.txt", file.Path);
    }

    [Fact]
    public async Task Invalid_utf8_in_a_file_is_flagged()
    {
        repo.CommitFile("l.txt", "café\n", "base");
        File.WriteAllBytes(System.IO.Path.Combine(repo.Path, "l.txt"), [0x63, 0x61, 0x66, 0xE9, 0x21, 0x0A]);

        DiffFile file = await FileAsync(new DiffTarget.WorkingTreeVsIndex(), "l.txt");

        Assert.True(file.HasInvalidEncoding);
    }

    [Fact]
    public async Task A_cancelled_token_stops_the_load()
    {
        repo.CommitFile("a.txt", "1\n", "base");
        RepoContext context = await DiffTestKit.OpenAsync(repo);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetFileDiffAsync(context, new DiffTarget.WorkingTreeVsIndex(), "a.txt", Standard, source.Token));
    }

    [Fact]
    public async Task Blobs_are_read_from_a_commit_the_index_and_the_disk()
    {
        GitObjectId first = repo.CommitFile("a.txt", "committed\n", "base");
        repo.Write("a.txt", "staged\n");
        repo.Git("add", "a.txt");
        repo.Write("a.txt", "on disk\n");
        RepoContext context = await DiffTestKit.OpenAsync(repo);

        byte[] fromCommit = await service.GetBlobAsync(context, first.ToString(), "a.txt", CancellationToken.None);
        byte[] fromIndex = await service.GetBlobAsync(context, DiffRevisions.Index, "a.txt", CancellationToken.None);
        byte[] fromDisk = await service.GetBlobAsync(context, DiffRevisions.WorkingTree, "a.txt", CancellationToken.None);

        Assert.Equal("committed\n", Encoding.UTF8.GetString(fromCommit));
        Assert.Equal("staged\n", Encoding.UTF8.GetString(fromIndex));
        Assert.Equal("on disk\n", Encoding.UTF8.GetString(fromDisk));
    }

    [Fact]
    public async Task A_missing_blob_fails_loudly()
    {
        GitObjectId first = repo.CommitFile("a.txt", "x\n", "base");
        RepoContext context = await DiffTestKit.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(() => service.GetBlobAsync(context, first.ToString(), "nope.txt", CancellationToken.None));
    }

    [Fact]
    public async Task The_content_reader_resolves_each_side_of_a_target_including_a_three_dot_merge_base()
    {
        repo.CommitFile("f.txt", "base\n", "base");
        repo.CheckoutNew("side");
        repo.CommitFile("f.txt", "side\n", "side");
        repo.Checkout("main");
        repo.CommitFile("other.txt", "o\n", "main");
        RepoContext context = await DiffTestKit.OpenAsync(repo);
        DiffContentReader reader = DiffTestKit.CreateContentReader();
        var range = new DiffTarget.CommitRange("main", "side", true);

        byte[] oldSide = await reader.ReadSideAsync(context, range, DiffSide.Old, "f.txt", CancellationToken.None);
        byte[] newSide = await reader.ReadSideAsync(context, range, DiffSide.New, "f.txt", CancellationToken.None);

        Assert.Equal("base\n", Encoding.UTF8.GetString(oldSide));
        Assert.Equal("side\n", Encoding.UTF8.GetString(newSide));
    }
}
