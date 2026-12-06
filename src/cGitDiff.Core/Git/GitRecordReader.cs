using System.Buffers;

namespace cGitDiff.Core.Git;

/// <summary>Splits a stdout stream into records over one pooled buffer, never allocating per record.</summary>
internal sealed class GitRecordReader : IDisposable
{
    private const int InitialBufferSize = 64 * 1024;
    private const int MinReadSize = 4 * 1024;
    private const int GrowthFactor = 2;
    private const byte NulByte = 0;
    private const byte LineFeedByte = (byte)'\n';

    private readonly Stream stream;
    private readonly GitDelimiter delimiter;
    private byte[] buffer = ArrayPool<byte>.Shared.Rent(InitialBufferSize);
    private int start;
    private int end;
    private int scanFrom;
    private bool endOfStream;

    public GitRecordReader(Stream stream, GitDelimiter delimiter)
    {
        this.stream = stream;
        this.delimiter = delimiter;
    }

    public GitRecord Current { get; private set; }

    public async ValueTask<bool> ReadNextAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        while (true)
        {
            if (TryTakeDelimited())
            {
                return true;
            }

            if (endOfStream)
            {
                return TakeRemainder();
            }

            MakeRoom();
            int read = await stream.ReadAsync(buffer.AsMemory(end), cancellationToken).ConfigureAwait(false);

            if (read == 0)
            {
                endOfStream = true;
                continue;
            }

            end += read;
        }
    }

    public void Dispose()
    {
        ArrayPool<byte>.Shared.Return(buffer);
        buffer = [];
    }

    private bool TryTakeDelimited()
    {
        if (delimiter == GitDelimiter.None)
        {
            return false;
        }

        byte separator = delimiter == GitDelimiter.Nul ? NulByte : LineFeedByte;
        int index = buffer.AsSpan(scanFrom, end - scanFrom).IndexOf(separator);

        if (index < 0)
        {
            scanFrom = end;
            return false;
        }

        int recordEnd = scanFrom + index;
        Current = new GitRecord(buffer.AsMemory(start, recordEnd - start));
        start = recordEnd + 1;
        scanFrom = start;
        return true;
    }

    private bool TakeRemainder()
    {
        if (end == start)
        {
            return false;
        }

        Current = new GitRecord(buffer.AsMemory(start, end - start));
        start = end;
        scanFrom = end;
        return true;
    }

    private void MakeRoom()
    {
        if (start == end)
        {
            start = end = scanFrom = 0;
        }

        if (buffer.Length - end >= MinReadSize)
        {
            return;
        }

        int used = end - start;
        byte[] target = buffer;

        if (used + MinReadSize > buffer.Length)
        {
            target = ArrayPool<byte>.Shared.Rent(buffer.Length * GrowthFactor);
        }

        buffer.AsSpan(start, used).CopyTo(target);

        if (!ReferenceEquals(target, buffer))
        {
            ArrayPool<byte>.Shared.Return(buffer);
            buffer = target;
        }

        scanFrom -= start;
        end = used;
        start = 0;
    }
}
