using System.Text;
using cGitDiff.Core.Diff;

namespace cGitDiff.Tests.Diff;

public sealed class DiffGitParserTests
{
    // Captured from `git diff --cached -M -U1` on a repository with a rename, a mode change and a name with a space.
    private static readonly string RenameModeOutput = DiffTestKit.Join(
        "diff --git a/keep.sh b/keep.sh",
        "old mode 100644",
        "new mode 100755",
        "diff --git a/r.txt b/r moved.txt",
        "similarity index 91%",
        "rename from r.txt",
        "rename to r moved.txt",
        "index 3179de8..6dd3a40 100644",
        "--- a/r.txt",
        "+++ b/r moved.txt\t",
        "@@ -4,3 +4,3 @@ line 3 of the original file for rename test",
        " line 4 of the original file for rename test",
        "-line 5 of the original file for rename test",
        "+LINE 5 of the original file for rename test",
        " line 6 of the original file for rename test");

    private static IReadOnlyList<DiffFile> Parse(string text)
    {
        return DiffGitParser.Parse(Encoding.UTF8.GetBytes(text));
    }

    [Fact]
    public void Empty_output_has_no_files()
    {
        Assert.Empty(DiffGitParser.Parse([]));
    }

    [Fact]
    public void A_mode_change_alone_has_no_hunks_and_both_modes()
    {
        DiffFile file = Parse(RenameModeOutput)[0];

        Assert.Equal("keep.sh", file.Path);
        Assert.Equal(DiffFileChangeStatus.Modified, file.Status);
        Assert.Equal("100644", file.OldMode);
        Assert.Equal("100755", file.NewMode);
        Assert.True(file.IsModeChanged);
        Assert.Empty(file.Hunks);
        Assert.False(file.IsBinary);
    }

    [Fact]
    public void A_rename_with_changes_has_both_names_the_function_context_and_numbered_lines()
    {
        IReadOnlyList<DiffFile> files = Parse(RenameModeOutput);

        Assert.Equal(2, files.Count);
        DiffFile file = files[1];
        Assert.Equal("r moved.txt", file.Path);
        Assert.Equal("r.txt", file.OldPath);
        Assert.Equal(DiffFileChangeStatus.Renamed, file.Status);
        DiffHunk hunk = Assert.Single(file.Hunks);
        Assert.Equal((4, 3, 4, 3), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount));
        Assert.Equal("line 3 of the original file for rename test", hunk.HeaderText);
        Assert.Equal([DiffLineKind.Context, DiffLineKind.Removed, DiffLineKind.Added, DiffLineKind.Context], hunk.Lines.Select(l => l.Kind));
        Assert.Equal((5, 0), (hunk.Lines[1].OldLineNumber, hunk.Lines[1].NewLineNumber));
        Assert.Equal((0, 5), (hunk.Lines[2].OldLineNumber, hunk.Lines[2].NewLineNumber));
        Assert.Equal((6, 6), (hunk.Lines[3].OldLineNumber, hunk.Lines[3].NewLineNumber));
    }

    [Fact]
    public void The_raw_header_is_everything_before_the_first_hunk()
    {
        DiffFile file = Parse(RenameModeOutput)[1];

        Assert.StartsWith("diff --git a/r.txt b/r moved.txt\n", file.RawHeader, StringComparison.Ordinal);
        Assert.EndsWith("+++ b/r moved.txt\t\n", file.RawHeader, StringComparison.Ordinal);
        Assert.DoesNotContain("@@", file.RawHeader, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pure_rename_has_no_hunks()
    {
        string text = DiffTestKit.Join("diff --git a/old.txt b/new name.txt", "similarity index 100%", "rename from old.txt", "rename to new name.txt");

        DiffFile file = Parse(text).Single();

        Assert.Equal(DiffFileChangeStatus.Renamed, file.Status);
        Assert.Equal("new name.txt", file.Path);
        Assert.Equal("old.txt", file.OldPath);
        Assert.Empty(file.Hunks);
    }

    [Fact]
    public void A_new_file_has_no_old_mode_and_a_deleted_file_has_no_new_mode()
    {
        string text = DiffTestKit.Join(
            "diff --git a/added.txt b/added.txt",
            "new file mode 100644",
            "index 0000000..2fa992c",
            "--- /dev/null",
            "+++ b/added.txt",
            "@@ -0,0 +1 @@",
            "+keep",
            "diff --git a/gone.txt b/gone.txt",
            "deleted file mode 100755",
            "index 2fa992c..0000000",
            "--- a/gone.txt",
            "+++ /dev/null",
            "@@ -1,2 +0,0 @@",
            "-one",
            "-two");

        IReadOnlyList<DiffFile> files = Parse(text);

        Assert.Equal((DiffFileChangeStatus.Added, "added.txt", null, "100644"), (files[0].Status, files[0].Path, files[0].OldMode, files[0].NewMode));
        Assert.Equal((DiffFileChangeStatus.Deleted, "gone.txt", "100755", null), (files[1].Status, files[1].Path, files[1].OldMode, files[1].NewMode));
        Assert.Equal((0, 0, 1, 1), (files[0].Hunks[0].OldStart, files[0].Hunks[0].OldCount, files[0].Hunks[0].NewStart, files[0].Hunks[0].NewCount));
        Assert.Equal(2, files[1].Hunks[0].OldCount);
    }

    [Fact]
    public void A_binary_file_is_flagged_and_has_no_hunks()
    {
        string text = DiffTestKit.Join("diff --git a/bin.dat b/bin.dat", "index b580dd7..e39c991 100644", "Binary files a/bin.dat and b/bin.dat differ");

        DiffFile file = Parse(text).Single();

        Assert.True(file.IsBinary);
        Assert.Equal("bin.dat", file.Path);
        Assert.Empty(file.Hunks);
    }

    [Fact]
    public void A_new_binary_file_takes_its_path_from_the_diff_line()
    {
        string text = DiffTestKit.Join("diff --git a/img/logo.png b/img/logo.png", "new file mode 100644", "index 0000000..e39c991", "Binary files /dev/null and b/img/logo.png differ");

        DiffFile file = Parse(text).Single();

        Assert.True(file.IsBinary);
        Assert.Equal("img/logo.png", file.Path);
        Assert.Equal(DiffFileChangeStatus.Added, file.Status);
    }

    [Fact]
    public void The_no_newline_marker_follows_the_line_it_belongs_to()
    {
        string text = DiffTestKit.Join(
            "diff --git a/ne.txt b/ne.txt",
            "index 117827f..660234e 100644",
            "--- a/ne.txt",
            "+++ b/ne.txt",
            "@@ -1 +1,2 @@",
            "-noeol",
            "\\ No newline at end of file",
            "+noeol",
            "+more",
            "\\ No newline at end of file");

        DiffHunk hunk = Parse(text).Single().Hunks.Single();

        Assert.Equal(
            [DiffLineKind.Removed, DiffLineKind.NoNewline, DiffLineKind.Added, DiffLineKind.Added, DiffLineKind.NoNewline],
            hunk.Lines.Select(l => l.Kind));
        Assert.Equal((1, 2), (hunk.Lines[2].NewLineNumber, hunk.Lines[3].NewLineNumber));
    }

    [Fact]
    public void A_carriage_return_stays_in_the_text_and_display_text_drops_it()
    {
        string text = "diff --git a/c.txt b/c.txt\nindex 1..2 100644\n--- a/c.txt\n+++ b/c.txt\n@@ -1,2 +1,2 @@\n x\r\n-y\r\n+z\r\n";

        DiffHunk hunk = Parse(text).Single().Hunks.Single();

        Assert.Equal("y\r", hunk.Lines[1].Text);
        Assert.Equal("y", hunk.Lines[1].DisplayText);
        Assert.Equal("x\r", hunk.Lines[0].Text);
    }

    [Fact]
    public void A_c_quoted_name_is_unquoted_with_octal_bytes_decoded_as_utf8()
    {
        string text = DiffTestKit.Join(
            "diff --git \"a/we\\tird \\303\\274.txt\" \"b/we\\tird \\303\\274.txt\"",
            "index 383ba0a..f27e9d5 100644",
            "--- \"a/we\\tird \\303\\274.txt\"",
            "+++ \"b/we\\tird \\303\\274.txt\"",
            "@@ -1 +1,2 @@",
            " a",
            "+b");

        DiffFile file = Parse(text).Single();

        Assert.Equal("we\tird ü.txt", file.Path);
    }

    [Fact]
    public void A_name_with_a_space_loses_the_trailing_tab_git_adds_to_it()
    {
        string text = DiffTestKit.Join(
            "diff --git a/my file.txt b/my file.txt",
            "index 1..2 100644",
            "--- a/my file.txt\t",
            "+++ b/my file.txt\t",
            "@@ -1 +1 @@",
            "-a",
            "+b");

        Assert.Equal("my file.txt", Parse(text).Single().Path);
    }

    [Fact]
    public void A_name_that_git_leaves_unquoted_with_non_ascii_letters_is_kept()
    {
        string text = DiffTestKit.Join("diff --git a/üml.txt b/üml.txt", "index 1..2 100644", "--- a/üml.txt", "+++ b/üml.txt", "@@ -1 +1,2 @@", " x", "+more");

        Assert.Equal("üml.txt", Parse(text).Single().Path);
    }

    [Fact]
    public void Invalid_utf8_shows_replacement_characters_and_sets_the_flag()
    {
        byte[] head = Encoding.UTF8.GetBytes("diff --git a/l.txt b/l.txt\nindex 1..2 100644\n--- a/l.txt\n+++ b/l.txt\n@@ -1 +1 @@\n-caf");
        byte[] tail = Encoding.UTF8.GetBytes("\n+ok\n");
        byte[] output = [.. head, 0xE9, .. tail];

        DiffFile file = DiffGitParser.Parse(output).Single();

        Assert.True(file.HasInvalidEncoding);
        Assert.Equal("caf�", file.Hunks[0].Lines[0].Text);
    }

    [Fact]
    public void Valid_text_does_not_set_the_invalid_flag()
    {
        DiffFile file = Parse(RenameModeOutput)[1];

        Assert.False(file.HasInvalidEncoding);
    }

    [Fact]
    public void A_change_that_only_adds_carriage_returns_is_an_eol_only_change()
    {
        string text = "diff --git a/c.txt b/c.txt\nindex 1..2 100644\n--- a/c.txt\n+++ b/c.txt\n@@ -1,2 +1,2 @@\n-a\n-b\n+a\r\n+b\r\n";

        DiffFile file = Parse(text).Single();

        Assert.True(file.IsEolOnly);
        Assert.False(file.IsEncodingOnly);
    }

    [Fact]
    public void A_change_that_only_adds_a_byte_order_mark_is_an_encoding_only_change()
    {
        string text = "diff --git a/b.txt b/b.txt\nindex 1..2 100644\n--- a/b.txt\n+++ b/b.txt\n@@ -1,2 +1,2 @@\n-first\n+﻿first\n second\n";

        DiffFile file = Parse(text).Single();

        Assert.True(file.IsEncodingOnly);
        Assert.False(file.IsEolOnly);
    }

    [Fact]
    public void A_real_content_change_is_neither_eol_nor_encoding_only()
    {
        DiffFile file = Parse(RenameModeOutput)[1];

        Assert.False(file.IsEolOnly);
        Assert.False(file.IsEncodingOnly);
    }

    [Fact]
    public void A_hunk_header_without_counts_means_one_line()
    {
        string text = DiffTestKit.Join("diff --git a/o.txt b/o.txt", "index 1..2 100644", "--- a/o.txt", "+++ b/o.txt", "@@ -3 +3 @@", "-a", "+b");

        DiffHunk hunk = Parse(text).Single().Hunks.Single();

        Assert.Equal((3, 1, 3, 1), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount));
    }

    [Fact]
    public void A_removed_line_that_looks_like_a_file_header_stays_in_its_hunk()
    {
        string text = DiffTestKit.Join("diff --git a/o.txt b/o.txt", "index 1..2 100644", "--- a/o.txt", "+++ b/o.txt", "@@ -1,2 +1 @@", "--- a/looks-like-a-header", "-b", "+c");

        DiffFile file = Parse(text).Single();

        Assert.Equal("o.txt", file.Path);
        Assert.Equal(["-- a/looks-like-a-header", "b", "c"], file.Hunks[0].Lines.Select(l => l.Text));
    }

    [Fact]
    public void Several_hunks_and_files_are_split()
    {
        string text = DiffTestKit.Join(
            "diff --git a/a.txt b/a.txt", "index 1..2 100644", "--- a/a.txt", "+++ b/a.txt",
            "@@ -1 +1 @@", "-a", "+b",
            "@@ -10 +10 @@", "-c", "+d",
            "diff --git a/z.txt b/z.txt", "index 1..2 100644", "--- a/z.txt", "+++ b/z.txt",
            "@@ -1 +1 @@", "-e", "+f");

        IReadOnlyList<DiffFile> files = Parse(text);

        Assert.Equal(["a.txt", "z.txt"], files.Select(f => f.Path));
        Assert.Equal(2, files[0].Hunks.Length);
        Assert.Single(files[1].Hunks);
    }

    [Fact]
    public void An_lfs_pointer_diff_is_recognized_from_its_first_line()
    {
        string text = DiffTestKit.Join(
            "diff --git a/big.bin b/big.bin", "index 1..2 100644", "--- a/big.bin", "+++ b/big.bin",
            "@@ -1,3 +1,3 @@",
            " version https://git-lfs.github.com/spec/v1",
            "-oid sha256:aaaa",
            "+oid sha256:bbbb",
            " size 12");

        DiffFile file = Parse(text).Single();

        Assert.True(DiffLfsPointers.IsLfsDiff(file));
        Assert.False(DiffLfsPointers.IsLfsDiff(Parse(RenameModeOutput)[1]));
    }

    [Fact]
    public void Parsing_never_throws_on_garbage()
    {
        byte[] garbage = [0x00, 0xFF, 0x0A, 0x40, 0x40, 0x20, 0x0A, 0x64, 0x69, 0x66, 0x66, 0x20, 0x2D, 0x2D, 0x67, 0x69, 0x74, 0x20];

        IReadOnlyList<DiffFile> files = DiffGitParser.Parse(garbage);

        Assert.NotNull(files);
    }
}
