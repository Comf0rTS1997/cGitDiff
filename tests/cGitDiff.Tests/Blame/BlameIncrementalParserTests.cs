using System.Text;
using cGitDiff.Core.Blame;

namespace cGitDiff.Tests.Blame;

public sealed class BlameIncrementalParserTests
{
    private const string Third = "51ba3bb5262d2d7788e499b22b472016b07f6fee";
    private const string Second = "bb381a13fbbb8b8c0b118e3d6cfc15924874316c";
    private const string First = "004436fe3ddc13eadc2588dc4198d7ec6b0742f6";
    private const string Rename = "6c296645d67580712050fed919dfd43c9c7d2d40";
    private const string Uncommitted = "0000000000000000000000000000000000000000";

    // Captured from `git blame --porcelain --incremental` on a file that was renamed between its second and third commit.
    private static readonly string Captured = string.Join('\n',
    [
        $"{Uncommitted} 5 5 1",
        "author Not Committed Yet",
        "author-mail <not.committed.yet>",
        "author-time 1793821899",
        "author-tz -0500",
        "committer Not Committed Yet",
        "committer-mail <not.committed.yet>",
        "committer-time 1793821899",
        "committer-tz -0500",
        "summary Version of g.txt from g.txt",
        $"previous {Third} g.txt",
        "filename g.txt",
        $"{Third} 4 4 1",
        "author T",
        "author-mail <t@e.com>",
        "author-time 1793821900",
        "author-tz -0500",
        "committer T",
        "committer-mail <t@e.com>",
        "committer-time 1793821900",
        "committer-tz -0500",
        "summary third",
        $"previous {Rename} g.txt",
        "filename g.txt",
        $"{Third} 6 6 1",
        $"previous {Rename} g.txt",
        "filename g.txt",
        $"{Second} 2 2 1",
        "author T",
        "author-mail <t@e.com>",
        "author-time 1793821800",
        "author-tz -0500",
        "committer T",
        "committer-mail <t@e.com>",
        "committer-time 1793821800",
        "committer-tz -0500",
        "summary second change",
        $"previous {First} f.txt",
        "filename f.txt",
        $"{First} 1 1 1",
        "author A. Lee",
        "author-mail <lee@e.com>",
        "author-time 1793821700",
        "author-tz +0100",
        "committer A. Lee",
        "committer-mail <lee@e.com>",
        "committer-time 1793821700",
        "committer-tz +0100",
        "summary first",
        "boundary",
        "filename f.txt",
        $"{First} 3 3 1",
        "filename f.txt",
        string.Empty,
    ]);

    private static IReadOnlyList<BlameChunk> Parse()
    {
        return BlameIncrementalParser.ParseAll(Encoding.UTF8.GetBytes(Captured));
    }

    [Fact]
    public void Every_block_ends_with_its_filename_line_and_becomes_one_chunk_in_stream_order()
    {
        IReadOnlyList<BlameChunk> chunks = Parse();

        Assert.Equal([5, 4, 6, 2, 1, 3], chunks.Select(chunk => chunk.FinalLine));
        Assert.All(chunks, chunk => Assert.Equal(1, chunk.LineCount));
    }

    [Fact]
    public void The_details_of_a_commit_are_read_once_and_shared_by_its_later_chunks()
    {
        IReadOnlyList<BlameChunk> chunks = Parse();

        BlameChunk firstOfThird = chunks[1];
        BlameChunk secondOfThird = chunks[2];
        Assert.Same(firstOfThird.Commit, secondOfThird.Commit);
        Assert.Equal(("T", "t@e.com", "third"), (firstOfThird.Commit.AuthorName, firstOfThird.Commit.AuthorEmail, firstOfThird.Commit.Summary));
        Assert.Equal(1793821900L, firstOfThird.Commit.AuthorTimeUnix);
    }

    [Fact]
    public void The_all_zero_id_marks_an_uncommitted_line()
    {
        BlameChunk chunk = Parse()[0];

        Assert.True(chunk.Commit.IsUncommitted);
        Assert.Equal("Not Committed Yet", chunk.Commit.AuthorName);
        Assert.Equal(Third, chunk.PreviousId?.ToString());
    }

    [Fact]
    public void A_boundary_commit_has_no_previous_and_a_later_chunk_of_it_stays_a_boundary()
    {
        IReadOnlyList<BlameChunk> chunks = Parse();

        Assert.True(chunks[4].Commit.IsBoundary);
        Assert.True(chunks[5].Commit.IsBoundary);
        Assert.Same(chunks[4].Commit, chunks[5].Commit);
        Assert.False(chunks[4].HasPrevious);
        Assert.Equal("A. Lee", chunks[4].Commit.AuthorName);
    }

    [Fact]
    public void Previous_and_filename_are_per_chunk_so_a_rename_shows_the_old_path()
    {
        IReadOnlyList<BlameChunk> chunks = Parse();

        BlameChunk fromBeforeTheRename = chunks[3];
        Assert.Equal("f.txt", fromBeforeTheRename.FilePath);
        Assert.Equal(("f.txt", First), (fromBeforeTheRename.PreviousPath, fromBeforeTheRename.PreviousId?.ToString()));
        Assert.Equal("g.txt", chunks[1].FilePath);
        Assert.True(chunks[1].HasPrevious);
    }

    [Fact]
    public void A_quoted_filename_is_unquoted()
    {
        string output = $"{Third} 1 1 2\nauthor T\nauthor-mail <t@e.com>\nauthor-time 5\nsummary s\nfilename \"dir/a \\\"b\\\"\\tc.txt\"\n";

        BlameChunk chunk = Assert.Single(BlameIncrementalParser.ParseAll(Encoding.UTF8.GetBytes(output)));

        Assert.Equal("dir/a \"b\"\tc.txt", chunk.FilePath);
        Assert.Equal(2, chunk.LineCount);
    }

    [Fact]
    public void Lines_that_are_not_part_of_a_block_are_ignored()
    {
        IReadOnlyList<BlameChunk> chunks = BlameIncrementalParser.ParseAll(Encoding.UTF8.GetBytes("warning: something\n\nauthor stray\n"));

        Assert.Empty(chunks);
    }

    [Fact]
    public void A_line_without_a_trailing_line_feed_still_closes_the_last_block()
    {
        string output = $"{Second} 7 9 3\nauthor T\nsummary s\nfilename x.txt";

        BlameChunk chunk = Assert.Single(BlameIncrementalParser.ParseAll(Encoding.UTF8.GetBytes(output)));

        Assert.Equal((7, 9, 3), (chunk.SourceLine, chunk.FinalLine, chunk.LineCount));
        Assert.Equal(11, chunk.LastLine);
    }
}
