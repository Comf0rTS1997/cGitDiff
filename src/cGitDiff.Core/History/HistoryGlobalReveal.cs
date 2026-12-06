namespace cGitDiff.Core.History;

/// <summary>What a replay frame shows: the first Count ranks of the plan; a row outside the plan is never revealed.</summary>
public readonly record struct HistoryGlobalReveal(HistoryGlobalReplayPlan Plan, int Count)
{
    public bool IsRevealed(int row)
    {
        return Plan.RankOf(row) < Count;
    }
}
