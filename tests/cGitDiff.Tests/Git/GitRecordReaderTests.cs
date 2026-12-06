using System.Text;

namespace cGitDiff.Tests.Git;

public sealed class GitRecordReaderTests
{
    [Fact]
    public async Task Splits_on_nul_and_returns_the_unterminated_tail()
    {
        List<string> records = await ReadAllAsync("one\0two\0three", GitDelimiter.Nul);

        Assert.Equal(["one", "two", "three"], records);
    }

    [Fact]
    public async Task Splits_on_line_feed_and_ignores_a_trailing_one()
    {
        List<string> records = await ReadAllAsync("a\nb\n", GitDelimiter.LineFeed);

        Assert.Equal(["a", "b"], records);
    }

    [Fact]
    public async Task Keeps_empty_records_between_delimiters()
    {
        List<string> records = await ReadAllAsync("a\0\0b\0", GitDelimiter.Nul);

        Assert.Equal(["a", string.Empty, "b"], records);
    }

    [Fact]
    public async Task Without_a_delimiter_the_whole_output_is_one_record()
    {
        List<string> records = await ReadAllAsync("a\nb\0c", GitDelimiter.None);

        Assert.Equal(["a\nb\0c"], records);
    }

    [Fact]
    public async Task Empty_output_has_no_records()
    {
        Assert.Empty(await ReadAllAsync(string.Empty, GitDelimiter.Nul));
        Assert.Empty(await ReadAllAsync(string.Empty, GitDelimiter.None));
    }

    [Fact]
    public async Task A_record_larger_than_the_buffer_grows_it_and_survives()
    {
        string big = new('x', 300_000);

        List<string> records = await ReadAllAsync($"head\0{big}\0tail", GitDelimiter.Nul);

        Assert.Equal(["head", big, "tail"], records);
    }

    [Fact]
    public async Task Many_small_records_cross_read_boundaries_intact()
    {
        string[] expected = Enumerable.Range(0, 50_000).Select(i => $"record-{i}").ToArray();
        string text = string.Join('\0', expected) + "\0";

        using var stream = new TrickleStream(Encoding.UTF8.GetBytes(text), 777);
        var actual = new List<string>();
        using var reader = new GitRecordReader(stream, GitDelimiter.Nul);

        while (await reader.ReadNextAsync(CancellationToken.None))
        {
            actual.Add(reader.Current.Text);
        }

        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task A_cancelled_token_stops_the_reader_even_while_records_are_still_buffered()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("one\0two\0three\0"));
        using var reader = new GitRecordReader(stream, GitDelimiter.Nul);
        using var cts = new CancellationTokenSource();

        Assert.True(await reader.ReadNextAsync(cts.Token));
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await reader.ReadNextAsync(cts.Token));
    }

    [Fact]
    public void Fields_splits_a_record_without_allocating_per_field()
    {
        var record = new GitRecord(Encoding.UTF8.GetBytes("a\0bb\0\0d"));
        var fields = new List<string>();

        foreach (ReadOnlySpan<byte> field in record.NulFields())
        {
            fields.Add(GitRecord.Decode(field));
        }

        Assert.Equal(["a", "bb", string.Empty, "d"], fields);
    }

    private static async Task<List<string>> ReadAllAsync(string text, GitDelimiter delimiter)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        using var reader = new GitRecordReader(stream, delimiter);
        var records = new List<string>();

        while (await reader.ReadNextAsync(CancellationToken.None))
        {
            records.Add(reader.Current.Text);
        }

        return records;
    }

    private sealed class TrickleStream : MemoryStream
    {
        private readonly int chunk;

        public TrickleStream(byte[] data, int chunk)
            : base(data)
        {
            this.chunk = chunk;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            return base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], cancellationToken);
        }
    }
}
