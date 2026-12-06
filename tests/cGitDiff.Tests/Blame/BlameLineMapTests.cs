using cGitDiff.Core.Blame;
using cGitDiff.Core.Git;

namespace cGitDiff.Tests.Blame;

public sealed class BlameLineMapTests
{
    private static readonly GitObjectId OldId = GitObjectId.Parse("1111111111111111111111111111111111111111");
    private static readonly GitObjectId MidId = GitObjectId.Parse("2222222222222222222222222222222222222222");
    private static readonly GitObjectId NewId = GitObjectId.Parse("3333333333333333333333333333333333333333");

    private static BlameCommit Commit(GitObjectId id, long time)
    {
        return new BlameCommit(id, "A", "a@e.com", time, "s", false);
    }

    private static BlameChunk Chunk(BlameCommit commit, int finalLine, int count)
    {
        return new BlameChunk(commit, finalLine, finalLine, count, "f.txt", null, null);
    }

    [Fact]
    public void Chunks_fill_their_lines_and_the_map_counts_what_is_annotated()
    {
        var map = new BlameLineMap(5);
        BlameCommit old = Commit(OldId, 10);

        map.Apply([Chunk(old, 1, 2), Chunk(old, 5, 1)]);

        Assert.Equal(3, map.AnnotatedCount);
        Assert.False(map.IsComplete);
        Assert.Null(map.ChunkAt(3));
        Assert.Same(old, map.CommitAt(5));
    }

    [Fact]
    public void A_chunk_past_the_end_of_the_file_is_clipped_and_a_repeated_line_is_counted_once()
    {
        var map = new BlameLineMap(3);
        BlameCommit commit = Commit(OldId, 10);

        map.Apply([Chunk(commit, 2, 10), Chunk(commit, 2, 1)]);

        Assert.Equal(2, map.AnnotatedCount);
        Assert.Null(map.ChunkAt(4));
    }

    [Fact]
    public void The_label_is_printed_on_the_first_line_of_each_run_of_one_commit()
    {
        var map = new BlameLineMap(5);
        BlameCommit old = Commit(OldId, 10);
        BlameCommit recent = Commit(NewId, 20);
        map.Apply([Chunk(old, 1, 2), Chunk(recent, 3, 1), Chunk(old, 4, 2)]);

        Assert.Equal([true, false, true, true, false], Enumerable.Range(1, 5).Select(map.IsBlockStart));
    }

    [Fact]
    public void Two_chunks_of_one_commit_next_to_each_other_form_one_run()
    {
        var map = new BlameLineMap(4);
        BlameCommit commit = Commit(OldId, 10);
        map.Apply([Chunk(commit, 1, 2), Chunk(commit, 3, 2)]);

        Assert.Equal([true, false, false, false], Enumerable.Range(1, 4).Select(map.IsBlockStart));
    }

    [Fact]
    public void The_version_grows_with_every_applied_batch()
    {
        var map = new BlameLineMap(1);
        int before = map.Version;

        map.Apply([Chunk(Commit(OldId, 1), 1, 1)]);

        Assert.True(map.Version > before);
    }

    [Fact]
    public void Heat_runs_from_the_newest_commit_to_the_oldest_and_an_uncommitted_line_is_the_hottest()
    {
        var map = new BlameLineMap(3);
        BlameCommit old = Commit(OldId, 10);
        BlameCommit mid = Commit(MidId, 20);
        BlameCommit recent = Commit(NewId, 30);
        map.Apply([Chunk(old, 1, 1), Chunk(mid, 2, 1), Chunk(recent, 3, 1)]);

        Assert.Equal([0, 2, 4], [map.AgeBucketOf(recent), map.AgeBucketOf(mid), map.AgeBucketOf(old)]);
    }

    [Fact]
    public void Buckets_spread_many_commits_over_all_six_steps()
    {
        BlameCommit[] commits = [.. Enumerable.Range(1, 12).Select(i => Commit(GitObjectId.Parse(new string(i.ToString("x")[0], 40)), i))];

        Dictionary<GitObjectId, int> buckets = BlameAgeBuckets.Compute(commits);

        Assert.Equal(BlameAgeBuckets.BucketCount, buckets.Values.Distinct().Count());
        Assert.Equal(0, buckets[commits[^1].Id]);
        Assert.Equal(BlameAgeBuckets.BucketCount - 1, buckets[commits[0].Id]);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("a", 1)]
    [InlineData("a\n", 1)]
    [InlineData("a\nb", 2)]
    [InlineData("a\r\nb\r\n", 2)]
    [InlineData("\n\n", 2)]
    public void Lines_are_counted_the_way_git_blame_counts_them(string text, int expected)
    {
        Assert.Equal(expected, BlameText.CountLines(text));
    }
}
