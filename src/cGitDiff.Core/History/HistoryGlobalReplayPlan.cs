namespace cGitDiff.Core.History;

/// <summary>The order a replay reveals the commits of a complete layout: by effective time, a parent always before its children.</summary>
public sealed class HistoryGlobalReplayPlan
{
    /// <summary>What RankOf returns for a row the plan does not hold, so no reveal count ever includes it.</summary>
    public const int NotInPlan = int.MaxValue;

    private readonly int[] rowAt;
    private readonly int[] rankOf;
    private readonly long[] secondsAt;

    private HistoryGlobalReplayPlan(int[] rowAt, int[] rankOf, long[] secondsAt)
    {
        this.rowAt = rowAt;
        this.rankOf = rankOf;
        this.secondsAt = secondsAt;
    }

    /// <summary>The rows the replay reveals; a row hidden on the map when the plan was built is not among them.</summary>
    public int Count => rowAt.Length;

    /// <summary>The effective time of rank 0, in unix seconds; 0 for an empty plan.</summary>
    public long StartSeconds => secondsAt.Length == 0 ? 0 : secondsAt[0];

    /// <summary>The effective time of the last rank, in unix seconds; 0 for an empty plan.</summary>
    public long EndSeconds => secondsAt.Length == 0 ? 0 : secondsAt[^1];

    /// <summary>Plans a replay of every row the map shows; throws when the layout is still streaming.</summary>
    public static HistoryGlobalReplayPlan Build(HistoryGlobalLayout layout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(layout);

        if (!layout.IsComplete)
        {
            throw new InvalidOperationException("A replay needs the complete map, but the history is still loading.");
        }

        HistoryGlobalLayout.ReplayTimes times = layout.ReadReplayTimes(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        int[] rowAt = OrderedRows(times.EffectiveSeconds, times.HiddenRow);
        cancellationToken.ThrowIfCancellationRequested();
        return Create(rowAt, times.EffectiveSeconds);
    }

    /// <summary>The row revealed at a rank, for a rank below Count.</summary>
    public int RowAt(int rank)
    {
        return rowAt[rank];
    }

    /// <summary>The rank of a row, or NotInPlan for a row that is hidden or outside the map.</summary>
    public int RankOf(int row)
    {
        return (uint)row < (uint)rankOf.Length ? rankOf[row] : NotInPlan;
    }

    /// <summary>The effective time of a rank; it never decreases with the rank.</summary>
    public long SecondsAt(int rank)
    {
        return secondsAt[rank];
    }

    /// <summary>How many commits have an effective time of at most the given second.</summary>
    public int CountAt(long seconds)
    {
        int low = 0;
        int high = secondsAt.Length;

        while (low < high)
        {
            int middle = low + ((high - low) / 2);

            if (secondsAt[middle] <= seconds)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private static int[] OrderedRows(long[] effective, int hiddenRow)
    {
        var rows = new int[hiddenRow >= 0 ? effective.Length - 1 : effective.Length];
        int next = 0;

        for (int row = 0; row < effective.Length; row++)
        {
            if (row != hiddenRow)
            {
                rows[next++] = row;
            }
        }

        rows.AsSpan().Sort(new ReplayOrder(effective));
        return rows;
    }

    private static HistoryGlobalReplayPlan Create(int[] rowAt, long[] effective)
    {
        var rankOf = new int[effective.Length];
        var secondsAt = new long[rowAt.Length];
        Array.Fill(rankOf, NotInPlan);

        for (int rank = 0; rank < rowAt.Length; rank++)
        {
            rankOf[rowAt[rank]] = rank;
            secondsAt[rank] = effective[rowAt[rank]];
        }

        return new HistoryGlobalReplayPlan(rowAt, rankOf, secondsAt);
    }

    /// <summary>Orders rows by effective time, and on a tie puts the older (greater) row first so a parent precedes its children.</summary>
    private readonly struct ReplayOrder : IComparer<int>
    {
        private readonly long[] effective;

        public ReplayOrder(long[] effective)
        {
            this.effective = effective;
        }

        public int Compare(int first, int second)
        {
            int byTime = effective[first].CompareTo(effective[second]);
            return byTime != 0 ? byTime : second.CompareTo(first);
        }
    }
}
