using System.Text;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Stash;

namespace cGitDiff.Tests.Stash;

public sealed class StashParserTests
{
    private const string Sha = "0123456789abcdef0123456789abcdef01234567";
    private const long UnixTime = 1_700_000_000;

    [Fact]
    public void A_custom_message_stash_splits_branch_and_message()
    {
        StashEntry entry = ParseList("stash@{3}", "On feature/x: half done", UnixTime);

        Assert.Equal(3, entry.Index);
        Assert.Equal("feature/x", entry.Branch);
        Assert.Equal("half done", entry.Message);
        Assert.Equal(Sha, entry.Id.ToString());
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(UnixTime), entry.Time);
    }

    [Fact]
    public void A_default_stash_keeps_git_text_after_the_branch()
    {
        StashEntry entry = ParseList("stash@{0}", "WIP on main: abc1234 Add blame view", UnixTime);

        Assert.Equal("main", entry.Branch);
        Assert.Equal("abc1234 Add blame view", entry.Message);
    }

    [Fact]
    public void A_detached_head_stash_has_no_branch()
    {
        StashEntry entry = ParseList("stash@{0}", "WIP on (no branch): abc1234 Add blame view", UnixTime);

        Assert.Null(entry.Branch);
        Assert.Equal("abc1234 Add blame view", entry.Message);
    }

    [Fact]
    public void A_message_that_contains_a_colon_keeps_everything_after_the_first_separator()
    {
        StashEntry entry = ParseList("stash@{0}", "On main: fix: parser", UnixTime);

        Assert.Equal("main", entry.Branch);
        Assert.Equal("fix: parser", entry.Message);
    }

    [Fact]
    public void A_subject_git_did_not_write_is_kept_whole_without_a_branch()
    {
        StashEntry entry = ParseList("stash@{0}", "autostash", UnixTime);

        Assert.Null(entry.Branch);
        Assert.Equal("autostash", entry.Message);
    }

    [Fact]
    public void A_record_with_missing_fields_is_a_loud_error()
    {
        var record = new GitRecord(Encoding.UTF8.GetBytes("stash@{0}\0" + Sha));

        Assert.Throws<InvalidDataException>(() => StashListParser.Parse(record));
    }

    [Fact]
    public void A_reference_that_is_not_a_stash_is_a_loud_error()
    {
        Assert.Throws<InvalidDataException>(() => ParseList("refs/heads/main", "On main: x", UnixTime));
    }

    [Fact]
    public void File_list_maps_every_status_letter()
    {
        IReadOnlyList<DiffFileChange> files = StashFileParser.Parse("M\0a.txt\0A\0b.txt\0D\0c.txt\0T\0d.txt\0U\0e.txt\0");

        Assert.Equal(
            [DiffFileChangeStatus.Modified, DiffFileChangeStatus.Added, DiffFileChangeStatus.Deleted, DiffFileChangeStatus.TypeChanged, DiffFileChangeStatus.Unmerged],
            files.Select(f => f.Status).ToArray());
        Assert.All(files, f => Assert.Null(f.OldPath));
    }

    [Fact]
    public void File_list_reads_renames_and_copies_with_two_paths()
    {
        IReadOnlyList<DiffFileChange> files = StashFileParser.Parse("R100\0old name.txt\0new name.txt\0C75\0from.txt\0to.txt\0");

        Assert.Equal(("new name.txt", "old name.txt", DiffFileChangeStatus.Renamed), (files[0].Path, files[0].OldPath, files[0].Status));
        Assert.Equal(("to.txt", "from.txt", DiffFileChangeStatus.Copied), (files[1].Path, files[1].OldPath, files[1].Status));
    }

    [Fact]
    public void An_empty_file_list_is_an_empty_result()
    {
        Assert.Empty(StashFileParser.Parse(string.Empty));
    }

    [Fact]
    public void A_file_list_cut_in_the_middle_of_a_rename_is_a_loud_error()
    {
        Assert.Throws<InvalidDataException>(() => StashFileParser.Parse("R100\0old.txt\0"));
    }

    [Fact]
    public void An_unknown_status_letter_is_a_loud_error()
    {
        Assert.Throws<InvalidDataException>(() => StashFileParser.Parse("X\0a.txt\0"));
    }

    private static StashEntry ParseList(string reference, string subject, long seconds)
    {
        var record = new GitRecord(Encoding.UTF8.GetBytes($"{reference}\0{Sha}\0{subject}\0{seconds}"));
        return StashListParser.Parse(record);
    }
}
