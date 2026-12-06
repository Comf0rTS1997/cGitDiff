using System.Text;
using cGitDiff.Core.Diff;

namespace cGitDiff.Tests.Diff;

public sealed class DiffChangeListParserTests
{
    // Captured from `git diff --cached --raw --numstat -z -M --full-index`; the sha columns are shortened for readability.
    private const string Zero = "0000000000000000000000000000000000000000";
    private const string Sha1 = "b580dd7b580dd7b580dd7b580dd7b580dd7b580d";
    private const string Sha2 = "e39c991e39c991e39c991e39c991e39c991e39c9";

    private static IReadOnlyList<DiffChangeEntry> Parse(string text)
    {
        return DiffChangeListParser.Parse(Encoding.UTF8.GetBytes(text));
    }

    [Fact]
    public void Raw_entries_and_numstat_entries_are_joined_in_order()
    {
        string text = $":100644 100644 {Sha1} {Sha2} M\0bin.dat\0:000000 100644 {Zero} {Sha2} A\0new file.txt\0-\t-\tbin.dat\0" + "1\t0\tnew file.txt\0";

        IReadOnlyList<DiffChangeEntry> entries = Parse(text);

        Assert.Equal(2, entries.Count);
        Assert.Equal(("bin.dat", DiffFileChangeStatus.Modified, true), (entries[0].Change.Path, entries[0].Change.Status, entries[0].Change.IsBinary));
        Assert.Null(entries[0].Change.Additions);
        Assert.Equal(("new file.txt", DiffFileChangeStatus.Added, false), (entries[1].Change.Path, entries[1].Change.Status, entries[1].Change.IsBinary));
        Assert.Equal(Zero, entries[1].OldBlob);
        Assert.Equal(Sha2, entries[1].NewBlob);
    }

    [Fact]
    public void A_rename_has_two_paths_in_the_raw_part_and_an_empty_path_with_two_names_in_the_numstat_part()
    {
        string text = $":100644 100644 {Sha1} {Sha1} R100\0old.txt\0new name.txt\0:100644 100644 {Sha1} {Sha2} M\0z.txt\0" + "0\t0\t\0old.txt\0new name.txt\0" + "2\t1\tz.txt\0";

        IReadOnlyList<DiffChangeEntry> entries = Parse(text);

        Assert.Equal(("new name.txt", "old.txt", DiffFileChangeStatus.Renamed), (entries[0].Change.Path, entries[0].Change.OldPath, entries[0].Change.Status));
        Assert.Equal((2, 1), (entries[1].Change.Additions, entries[1].Change.Deletions));
    }

    [Fact]
    public void Every_status_letter_maps_to_a_status()
    {
        string text = $":100644 100644 {Sha1} {Sha2} T\0t\0:100644 100644 {Sha1} {Sha2} U\0u\0:100644 000000 {Sha1} {Zero} D\0d\0:100644 100644 {Sha1} {Sha2} C75\0src\0copy\0";

        IReadOnlyList<DiffChangeEntry> entries = Parse(text);

        Assert.Equal([DiffFileChangeStatus.TypeChanged, DiffFileChangeStatus.Unmerged, DiffFileChangeStatus.Deleted, DiffFileChangeStatus.Copied], entries.Select(e => e.Change.Status));
        Assert.Equal("src", entries[3].Change.OldPath);
    }

    [Fact]
    public void Empty_or_damaged_output_gives_no_entries_instead_of_throwing()
    {
        Assert.Empty(Parse(string.Empty));
        Assert.Empty(Parse(":broken\0"));
        Assert.Empty(Parse($":100644 100644 {Sha1} {Sha2} R100\0only-one-path\0"));
    }
}
