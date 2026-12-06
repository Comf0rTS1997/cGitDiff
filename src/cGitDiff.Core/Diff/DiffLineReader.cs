namespace cGitDiff.Core.Diff;

/// <summary>Walks the lf-terminated lines of a byte buffer without copying them.</summary>
internal ref struct DiffLineReader
{
    private const byte LineFeed = (byte)'\n';

    private ReadOnlySpan<byte> remaining;

    public DiffLineReader(ReadOnlySpan<byte> data)
    {
        remaining = data;
    }

    public bool TryRead(out ReadOnlySpan<byte> line)
    {
        if (remaining.IsEmpty)
        {
            line = default;
            return false;
        }

        int index = remaining.IndexOf(LineFeed);

        if (index < 0)
        {
            line = remaining;
            remaining = default;
            return true;
        }

        line = remaining[..index];
        remaining = remaining[(index + 1)..];
        return true;
    }
}
