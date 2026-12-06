namespace cGitDiff.Core.Diff;

/// <summary>Collects the lines of one hunk, counting them against the header so it knows where the hunk ends.</summary>
internal sealed class DiffGitHunkBuilder
{
    private const byte ContextMarker = (byte)' ';
    private const byte AddedMarker = (byte)'+';
    private const byte RemovedMarker = (byte)'-';
    private const byte NoNewlineMarker = (byte)'\\';

    private readonly List<DiffLine> lines = [];
    private readonly int oldStart;
    private readonly int oldCount;
    private readonly int newStart;
    private readonly int newCount;
    private readonly string headerText;
    private int oldRemaining;
    private int newRemaining;
    private int oldLine;
    private int newLine;

    public DiffGitHunkBuilder(int oldStart, int oldCount, int newStart, int newCount, string headerText)
    {
        this.oldStart = oldStart;
        this.oldCount = oldCount;
        this.newStart = newStart;
        this.newCount = newCount;
        this.headerText = headerText;
        oldRemaining = oldCount;
        newRemaining = newCount;
        oldLine = oldStart;
        newLine = newStart;
    }

    public bool IsComplete => oldRemaining <= 0 && newRemaining <= 0;

    public bool HasInvalidEncoding { get; private set; }

    /// <summary>Adds a line that follows the previous one; false when the line does not belong to the hunk.</summary>
    public bool TryAdd(ReadOnlySpan<byte> line)
    {
        if (!line.IsEmpty && line[0] == NoNewlineMarker)
        {
            lines.Add(new DiffLine(DiffLineKind.NoNewline, 0, 0, DiffText.Decode(line)));
            return true;
        }

        if (IsComplete)
        {
            return false;
        }

        byte marker = line.IsEmpty ? ContextMarker : line[0];
        ReadOnlySpan<byte> content = line.IsEmpty ? line : line[1..];
        bool invalid = false;
        string text = DiffText.Decode(content, ref invalid);
        HasInvalidEncoding |= invalid;

        switch (marker)
        {
            case AddedMarker:
                lines.Add(new DiffLine(DiffLineKind.Added, 0, newLine++, text));
                newRemaining--;
                return true;
            case RemovedMarker:
                lines.Add(new DiffLine(DiffLineKind.Removed, oldLine++, 0, text));
                oldRemaining--;
                return true;
            case ContextMarker:
                lines.Add(new DiffLine(DiffLineKind.Context, oldLine++, newLine++, text));
                oldRemaining--;
                newRemaining--;
                return true;
            default:
                return false;
        }
    }

    public DiffHunk Build()
    {
        return new DiffHunk(oldStart, oldCount, newStart, newCount, headerText, lines.ToArray());
    }
}
