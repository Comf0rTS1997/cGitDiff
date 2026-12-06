using cGitDiff.Core.Lfs;

namespace cGitDiff.Tests.Lfs;

public sealed class LfsParserTests
{
    private const string VerifiedJson = """
        {"ours":[{"id":"17","path":"art/logo.psd","owner":{"name":"me"},"locked_at":"2024-05-06T07:08:09Z"}],
         "theirs":[{"id":"18","path":"docs/spec.docx","owner":{"name":"Alice"},"locked_at":"2024-05-07T07:08:09Z"}]}
        """;

    private const string PlainJson = """
        [{"id":"17","path":"art/logo.psd","owner":{"name":"me"},"locked_at":"2024-05-06T07:08:09Z"},
         {"id":"18","path":"docs/spec.docx","owner":{"name":"Alice"},"locked_at":"2024-05-07T07:08:09Z"},
         {"id":19,"path":"no-owner.bin","owner":null}]
        """;

    private const string AttributesText = """
        # Binary assets
        *.bin filter=lfs diff=lfs merge=lfs -text
        "my files/*.zip" filter=lfs diff=lfs merge=lfs -text lockable
        *.txt text eol=lf
        *.keep -filter
        [attr]lfs filter=lfs
        docs/*.psd   diff=lfs  filter=lfs   -text
        """;

    [Fact]
    public void Verified_locks_take_ownership_from_the_server_split()
    {
        IReadOnlyList<LfsLock> locks = LfsLockParser.ParseVerified(VerifiedJson);

        Assert.Equal(2, locks.Count);
        LfsLock mine = Assert.Single(locks, held => held.IsMine);
        Assert.Equal("art/logo.psd", mine.Path);
        Assert.Equal("me", mine.Owner);
        Assert.Equal("17", mine.Id);
        Assert.Equal(new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.Zero), mine.LockedAt);
        LfsLock theirs = Assert.Single(locks, held => !held.IsMine);
        Assert.Equal("Alice", theirs.Owner);
    }

    [Fact]
    public void Verified_locks_of_an_empty_answer_are_empty()
    {
        Assert.Empty(LfsLockParser.ParseVerified("""{"ours":[],"theirs":[]}"""));
    }

    [Fact]
    public void Plain_locks_compare_the_owner_with_the_current_user_ignoring_case()
    {
        IReadOnlyList<LfsLock> locks = LfsLockParser.ParsePlain(PlainJson, "ME");

        Assert.Equal(3, locks.Count);
        Assert.True(locks[0].IsMine);
        Assert.False(locks[1].IsMine);
        Assert.Equal(string.Empty, locks[2].Owner);
        Assert.Equal("19", locks[2].Id);
    }

    [Fact]
    public void Plain_locks_without_a_known_user_are_nobodys_own()
    {
        IReadOnlyList<LfsLock> locks = LfsLockParser.ParsePlain(PlainJson, null);

        Assert.All(locks, held => Assert.False(held.IsMine));
    }

    [Fact]
    public void Patterns_keep_only_lines_with_the_lfs_filter_and_read_quoted_patterns()
    {
        IReadOnlyList<LfsPattern> patterns = LfsPatternParser.Parse("sub/.gitattributes", AttributesText);

        Assert.Equal(["*.bin", "my files/*.zip", "docs/*.psd"], patterns.Select(pattern => pattern.Pattern));
        Assert.All(patterns, pattern => Assert.Equal("sub/.gitattributes", pattern.Source));
        Assert.Equal([false, true, false], patterns.Select(pattern => pattern.IsLockable));
    }

    [Fact]
    public void A_pattern_line_that_never_closes_its_quote_is_ignored()
    {
        Assert.Empty(LfsPatternParser.Parse(".gitattributes", "\"broken filter=lfs\n"));
    }

    [Fact]
    public void Attribute_output_lists_only_paths_with_the_lfs_filter()
    {
        const string output = "a.bin\0filter\0lfs\0b.txt\0filter\0unspecified\0dir/c.bin\0filter\0lfs\0d.txt\0filter\0other\0";

        HashSet<string> tracked = LfsAttributeParser.ParseTracked(output);

        Assert.Equal(["a.bin", "dir/c.bin"], tracked.Order());
    }

    [Fact]
    public void Attribute_input_ends_every_path_with_a_nul()
    {
        byte[] input = LfsAttributeParser.BuildInput(["a.bin", "dir/b.txt"]);

        Assert.Equal("a.bin\0dir/b.txt\0", System.Text.Encoding.UTF8.GetString(input));
    }
}
