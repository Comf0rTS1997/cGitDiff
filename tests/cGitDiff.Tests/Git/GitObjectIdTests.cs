using System.Text;

namespace cGitDiff.Tests.Git;

public sealed class GitObjectIdTests
{
    private const string Sha1Hex = "2c3f2db9f13608e81b30a7b2b05137fe810dfe75";
    private const string Sha256Hex = "6e340b9cffb37a989ca544e6bb780a2c78901d3fb33738768511a30617afa01d";

    [Theory]
    [InlineData(Sha1Hex)]
    [InlineData(Sha256Hex)]
    public void Parse_chars_round_trips_to_the_same_text(string hex)
    {
        GitObjectId id = GitObjectId.Parse(hex.AsSpan());

        Assert.Equal(hex, id.ToString());
        Assert.Equal(hex.Length / 2, id.ByteLength);
    }

    [Theory]
    [InlineData(Sha1Hex)]
    [InlineData(Sha256Hex)]
    public void Parse_utf8_bytes_round_trips_to_the_same_text(string hex)
    {
        GitObjectId id = GitObjectId.Parse(Encoding.ASCII.GetBytes(hex));

        Assert.Equal(hex, id.ToString());
    }

    [Fact]
    public void Parse_accepts_upper_case_and_prints_lower_case()
    {
        GitObjectId id = GitObjectId.Parse(Sha1Hex.ToUpperInvariant().AsSpan());

        Assert.Equal(Sha1Hex, id.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("2c3f2db9f13608e81b30a7b2b05137fe810dfe7")]
    [InlineData("2c3f2db9f13608e81b30a7b2b05137fe810dfe7g")]
    [InlineData("2c3f2db9f13608e81b30a7b2b05137fe810dfe7 ")]
    public void TryParse_rejects_malformed_text(string text)
    {
        Assert.False(GitObjectId.TryParse(text.AsSpan(), out GitObjectId id));
        Assert.True(id.IsEmpty);
    }

    [Fact]
    public void TryParse_rejects_non_ascii_bytes()
    {
        byte[] bytes = Encoding.ASCII.GetBytes(Sha1Hex);
        bytes[3] = 0xC3;

        Assert.False(GitObjectId.TryParse(bytes, out _));
    }

    [Fact]
    public void FromBytes_and_CopyTo_round_trip_raw_bytes()
    {
        byte[] raw = Convert.FromHexString(Sha256Hex);

        GitObjectId id = GitObjectId.FromBytes(raw);
        byte[] copy = new byte[id.ByteLength];
        id.CopyTo(copy);

        Assert.Equal(raw, copy);
        Assert.Equal(Sha256Hex, id.ToString());
    }

    [Fact]
    public void FromBytes_rejects_wrong_length()
    {
        Assert.Throws<ArgumentException>(() => GitObjectId.FromBytes(new byte[19]));
    }

    [Fact]
    public void ToShortString_returns_the_leading_characters_and_clamps()
    {
        GitObjectId id = GitObjectId.Parse(Sha1Hex.AsSpan());

        Assert.Equal("2c3f2db", id.ToShortString(7));
        Assert.Equal(Sha1Hex, id.ToShortString(500));
        Assert.Equal(string.Empty, id.ToShortString(0));
    }

    [Fact]
    public void Equal_ids_have_equal_hash_codes_and_unequal_ids_differ()
    {
        GitObjectId first = GitObjectId.Parse(Sha1Hex.AsSpan());
        GitObjectId same = GitObjectId.Parse(Encoding.ASCII.GetBytes(Sha1Hex));
        GitObjectId other = GitObjectId.Parse("2c3f2db9f13608e81b30a7b2b05137fe810dfe76".AsSpan());

        Assert.Equal(first, same);
        Assert.True(first == same);
        Assert.Equal(first.GetHashCode(), same.GetHashCode());
        Assert.NotEqual(first, other);
        Assert.True(first != other);
    }

    [Fact]
    public void Sha1_and_sha256_ids_that_share_leading_bytes_are_not_equal()
    {
        GitObjectId sha1 = GitObjectId.Parse(new string('a', GitObjectId.Sha1HexLength).AsSpan());
        GitObjectId sha256 = GitObjectId.Parse(new string('a', GitObjectId.Sha256HexLength).AsSpan());

        Assert.NotEqual(sha1, sha256);
    }

    [Fact]
    public void CompareTo_orders_by_hex_text()
    {
        GitObjectId low = GitObjectId.Parse("00000000000000000000000000000000000000ff".AsSpan());
        GitObjectId high = GitObjectId.Parse("ff00000000000000000000000000000000000000".AsSpan());

        Assert.True(low.CompareTo(high) < 0);
        Assert.True(high.CompareTo(low) > 0);
        Assert.Equal(0, low.CompareTo(low));
    }

    [Fact]
    public void Empty_is_empty_and_zero_id_is_not()
    {
        GitObjectId zero = GitObjectId.Parse(new string('0', GitObjectId.Sha1HexLength).AsSpan());

        Assert.True(GitObjectId.Empty.IsEmpty);
        Assert.False(zero.IsEmpty);
        Assert.True(zero.IsZero);
        Assert.Equal(string.Empty, GitObjectId.Empty.ToString());
    }

    [Fact]
    public void A_hundred_thousand_ids_work_as_dictionary_keys()
    {
        var ids = new Dictionary<GitObjectId, int>();
        byte[] raw = new byte[GitObjectId.Sha1ByteLength];

        for (int i = 0; i < 100_000; i++)
        {
            BitConverter.TryWriteBytes(raw, i);
            raw[GitObjectId.Sha1ByteLength - 1] = (byte)(i % 251);
            ids[GitObjectId.FromBytes(raw)] = i;
        }

        Assert.Equal(100_000, ids.Count);
    }
}
