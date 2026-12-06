using System.Text;
using cGitDiff.Core.Status;

namespace cGitDiff.Tests.Changes;

public sealed class ChangesStatusParserTests
{
    private const string ZeroId = "0000000000000000000000000000000000000000";
    private const string OtherId = "1111111111111111111111111111111111111111";

    [Fact]
    public void Reads_the_branch_headers()
    {
        StatusWorkingTree status = Parse(
            $"# branch.oid {OtherId}",
            "# branch.head feature/x",
            "# branch.upstream origin/feature/x",
            "# branch.ab +3 -1");

        StatusBranchHeader header = status.Header;
        Assert.Equal("feature/x", header.Branch);
        Assert.Equal(OtherId, header.HeadId.ToString());
        Assert.Equal("origin/feature/x", header.Upstream);
        Assert.Equal(3, header.Ahead);
        Assert.Equal(1, header.Behind);
        Assert.True(header.HasUpstream);
        Assert.False(header.IsDetached);
    }

    [Fact]
    public void An_upstream_without_the_ahead_behind_line_is_gone()
    {
        StatusWorkingTree gone = Parse($"# branch.oid {OtherId}", "# branch.head feat", "# branch.upstream origin/feat");
        StatusWorkingTree inSync = Parse($"# branch.oid {OtherId}", "# branch.head feat", "# branch.upstream origin/feat", "# branch.ab +0 -0");
        StatusWorkingTree noUpstream = Parse($"# branch.oid {OtherId}", "# branch.head feat");

        Assert.True(gone.Header.UpstreamGone);
        Assert.True(gone.Header.HasUpstream);
        Assert.False(inSync.Header.UpstreamGone);
        Assert.False(noUpstream.Header.UpstreamGone);
    }

    [Fact]
    public void Reports_an_unborn_branch_as_an_empty_head_id()
    {
        StatusWorkingTree status = Parse("# branch.oid (initial)", "# branch.head main");

        Assert.True(status.Header.HeadId.IsEmpty);
        Assert.Equal("main", status.Header.Branch);
        Assert.False(status.Header.HasUpstream);
    }

    [Fact]
    public void Reports_a_detached_head_as_no_branch()
    {
        StatusWorkingTree status = Parse($"# branch.oid {OtherId}", "# branch.head (detached)");

        Assert.True(status.Header.IsDetached);
        Assert.Null(status.Header.Branch);
    }

    [Fact]
    public void Reads_ordinary_entries_and_keeps_spaces_in_paths()
    {
        StatusWorkingTree status = Parse(
            $"1 .M N... 100644 100644 100644 {ZeroId} {ZeroId} src/my file.cs",
            $"1 A. N... 000000 100644 100644 {ZeroId} {OtherId} new.txt",
            $"1 MD N... 100644 100644 000000 {ZeroId} {ZeroId} both.txt");

        Assert.Equal(["src/my file.cs", "new.txt", "both.txt"], status.Entries.Select(e => e.Path).ToArray());
        StatusEntry modified = status.Entries[0];
        Assert.Equal(StatusCode.Unmodified, modified.IndexStatus);
        Assert.Equal(StatusCode.Modified, modified.WorktreeStatus);
        Assert.True(modified.IsUnstaged);
        Assert.False(modified.IsStaged);
        Assert.True(status.Entries[1].IsStaged);
        Assert.False(status.Entries[1].IsUnstaged);
        Assert.True(status.Entries[2].IsStaged);
        Assert.True(status.Entries[2].IsUnstaged);
    }

    [Fact]
    public void Reads_a_rename_with_the_original_path_from_the_next_record()
    {
        StatusWorkingTree status = Parse(
            $"2 R. N... 100644 100644 100644 {ZeroId} {ZeroId} R100 new name.txt",
            "old name.txt",
            $"1 .M N... 100644 100644 100644 {ZeroId} {ZeroId} after.txt");

        Assert.Equal(2, status.Entries.Length);
        StatusEntry rename = status.Entries[0];
        Assert.Equal("new name.txt", rename.Path);
        Assert.Equal("old name.txt", rename.OriginalPath);
        Assert.Equal(StatusCode.Renamed, rename.IndexStatus);
        Assert.True(rename.IsStaged);
        Assert.Equal("after.txt", status.Entries[1].Path);
        Assert.Null(status.Entries[1].OriginalPath);
    }

    [Theory]
    [InlineData("DD", StatusConflictKind.BothDeleted)]
    [InlineData("AU", StatusConflictKind.AddedByUs)]
    [InlineData("UD", StatusConflictKind.DeletedByThem)]
    [InlineData("UA", StatusConflictKind.AddedByThem)]
    [InlineData("DU", StatusConflictKind.DeletedByUs)]
    [InlineData("AA", StatusConflictKind.BothAdded)]
    [InlineData("UU", StatusConflictKind.BothModified)]
    public void Reads_every_conflict_kind(string xy, StatusConflictKind expected)
    {
        StatusWorkingTree status = Parse($"u {xy} N... 100644 100644 100644 100644 {ZeroId} {ZeroId} {ZeroId} dir/conflicted file.txt");

        StatusEntry entry = Assert.Single(status.Entries);
        Assert.Equal(expected, entry.Conflict);
        Assert.Equal("dir/conflicted file.txt", entry.Path);
        Assert.True(entry.IsConflicted);
        Assert.False(entry.IsStaged);
        Assert.False(entry.IsUnstaged);
    }

    [Fact]
    public void Reads_untracked_and_ignored_entries()
    {
        StatusWorkingTree status = Parse("? notes/todo list.md", "! build/output.dll");

        StatusEntry untracked = status.Entries[0];
        Assert.Equal("notes/todo list.md", untracked.Path);
        Assert.True(untracked.IsUntracked);
        Assert.True(untracked.IsUnstaged);
        Assert.False(untracked.IsStaged);
        StatusEntry ignored = status.Entries[1];
        Assert.False(ignored.IsUntracked);
        Assert.False(ignored.IsStaged);
        Assert.False(ignored.IsUnstaged);
    }

    [Fact]
    public void Marks_submodule_entries()
    {
        StatusWorkingTree status = Parse($"1 .M S.M. 160000 160000 160000 {ZeroId} {ZeroId} libs/sub");

        Assert.True(Assert.Single(status.Entries).IsSubmodule);
    }

    [Fact]
    public void Reads_non_ascii_paths_as_utf8()
    {
        StatusWorkingTree status = Parse("? tést/ü中.txt");

        Assert.Equal("tést/ü中.txt", Assert.Single(status.Entries).Path);
    }

    [Fact]
    public void Throws_on_a_truncated_record()
    {
        Assert.Throws<FormatException>(() => Parse("1 .M"));
    }

    [Fact]
    public void Gives_an_empty_status_for_empty_output()
    {
        StatusWorkingTree status = StatusParser.Parse([]);

        Assert.Empty(status.Entries);
        Assert.True(status.Header.HeadId.IsEmpty);
    }

    private static StatusWorkingTree Parse(params string[] records)
    {
        byte[] output = Encoding.UTF8.GetBytes(string.Join('\0', records) + '\0');
        return StatusParser.Parse(output);
    }
}
