namespace cGitDiff.Core.History;

/// <summary>The part of the map a replay frame shows, with the nodes lagging the edges while they pop in.</summary>
public readonly record struct HistoryGlobalRevealFilter(HistoryGlobalReplayPlan? Plan, int EdgeCount, int NodeCount)
{
    public static HistoryGlobalRevealFilter All => default;

    public bool IsActive => Plan is not null;

    public static HistoryGlobalRevealFilter Of(HistoryGlobalReveal reveal)
    {
        return new HistoryGlobalRevealFilter(reveal.Plan, reveal.Count, reveal.Count);
    }

    /// <summary>True when the row is revealed, so its edges, label and hit area exist.</summary>
    public bool ShowsRow(int row)
    {
        return Plan is null || IsBelow(row, EdgeCount);
    }

    /// <summary>True when the row's node is drawn, which lags ShowsRow while the node pops in.</summary>
    public bool ShowsNode(int row)
    {
        return Plan is null || IsBelow(row, NodeCount);
    }

    private bool IsBelow(int row, int count)
    {
        return Plan!.RankOf(row) < count;
    }
}
