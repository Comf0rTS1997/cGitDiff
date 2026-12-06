namespace cGitDiff.Diff;

/// <summary>How many lines of one collapsed region are revealed next to the hunk before it (Head) and the hunk after it (Tail).</summary>
public readonly record struct DiffGapReveal(int Head, int Tail);

/// <summary>Which collapsed regions of a file diff the user opened, and by how much; immutable, so a change makes a new value.</summary>
public sealed class DiffExpansion
{
    /// <summary>Lines one Expand click reveals.</summary>
    public const int StepLines = 20;

    private static readonly DiffGapReveal Nothing = default;

    private static readonly DiffGapReveal Everything = new(int.MaxValue, 0);

    private readonly Dictionary<int, DiffGapReveal> reveals;
    private readonly bool isWholeFile;

    private DiffExpansion(Dictionary<int, DiffGapReveal> reveals, bool isWholeFile)
    {
        this.reveals = reveals;
        this.isWholeFile = isWholeFile;
    }

    public static DiffExpansion Empty { get; } = new([], false);

    /// <summary>Every collapsed region fully open, whatever its size; the builder cuts the amount to the region.</summary>
    public static DiffExpansion WholeFile { get; } = new([], true);

    public DiffGapReveal Get(int gapIndex)
    {
        return isWholeFile ? Everything : reveals.GetValueOrDefault(gapIndex, Nothing);
    }

    /// <summary>Opens a region by one step in a direction, or fully; the amounts stay within the region's size.</summary>
    public DiffExpansion Expand(int gapIndex, DiffExpandDirection direction, int gapSize)
    {
        if (isWholeFile)
        {
            return this;
        }

        DiffGapReveal current = Get(gapIndex);
        DiffGapReveal next = direction switch
        {
            DiffExpandDirection.Up => current with { Tail = current.Tail + StepLines },
            DiffExpandDirection.Down => current with { Head = current.Head + StepLines },
            _ => new DiffGapReveal(gapSize, 0),
        };

        int head = Math.Min(next.Head, gapSize);
        int tail = Math.Min(next.Tail, gapSize - head);
        var copy = new Dictionary<int, DiffGapReveal>(reveals) { [gapIndex] = new DiffGapReveal(head, tail) };
        return new DiffExpansion(copy, false);
    }
}
