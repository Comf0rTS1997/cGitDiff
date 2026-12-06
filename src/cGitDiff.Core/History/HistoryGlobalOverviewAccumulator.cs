namespace cGitDiff.Core.History;

/// <summary>The lane-run counts of one overview chunk, kept so a growing reveal only adds new rows.</summary>
public sealed class HistoryGlobalOverviewAccumulator
{
    private const int NotMarked = -1;

    private HistoryGlobalReplayPlan? plan;
    private double left;
    private double right;
    private double bucketWidth;
    private int laneCount;

    /// <summary>The rows the last query marked.</summary>
    public int LastRowsTouched { get; internal set; }

    /// <summary>How many ranks of the plan the counts hold.</summary>
    internal int Marked { get; set; } = NotMarked;

    internal int[] Counts { get; private set; } = [];

    internal double Left => left;

    internal double GridRight { get; private set; }

    internal double InverseWidth { get; private set; }

    internal int Buckets { get; private set; }

    internal int Stride { get; private set; }

    internal bool Matches(HistoryGlobalReplayPlan other, double chunkLeft, double chunkRight, double width, int lanes)
    {
        return ReferenceEquals(plan, other) && left == chunkLeft && right == chunkRight && bucketWidth == width && laneCount == lanes && Marked != NotMarked;
    }

    /// <summary>Counts again from nothing, for a seek back, a new plan or another chunk.</summary>
    internal void Reset(HistoryGlobalReplayPlan newPlan, double chunkLeft, double chunkRight, double width, int lanes, int channels)
    {
        plan = newPlan;
        left = chunkLeft;
        right = chunkRight;
        bucketWidth = width;
        laneCount = lanes;
        InverseWidth = 1 / width;
        Buckets = Math.Max(1, (int)Math.Ceiling((chunkRight - chunkLeft) / width));
        GridRight = chunkLeft + (Buckets * width);
        Stride = lanes * channels;
        int size = (Buckets + 1) * Stride;

        if (Counts.Length == size)
        {
            Array.Clear(Counts);
        }
        else
        {
            Counts = new int[size];
        }

        Marked = 0;
    }
}
