namespace cGitDiff.Core.History;

/// <summary>The icons a pill can carry; the demo draws them as 16 unit strokes before the text.</summary>
public enum HistoryGlobalPillIcon
{
    None,
    Check,
    Tag,
    Cloud,
    Worktree,
    Stash,
    Changes,
    Close,
    Bisect,
}

/// <summary>Which icon a kind of pill carries, so the layout reserves room for it and the renderer draws it.</summary>
public static class HistoryGlobalPillIcons
{
    public static HistoryGlobalPillIcon Of(HistoryGlobalPillKind kind)
    {
        return kind switch
        {
            HistoryGlobalPillKind.CurrentBranch or HistoryGlobalPillKind.DetachedHead => HistoryGlobalPillIcon.Check,
            HistoryGlobalPillKind.Tag => HistoryGlobalPillIcon.Tag,
            HistoryGlobalPillKind.RemoteBranch => HistoryGlobalPillIcon.Cloud,
            HistoryGlobalPillKind.OtherWorktree => HistoryGlobalPillIcon.Worktree,
            HistoryGlobalPillKind.Stash => HistoryGlobalPillIcon.Stash,
            HistoryGlobalPillKind.Uncommitted => HistoryGlobalPillIcon.Changes,
            HistoryGlobalPillKind.BisectGood => HistoryGlobalPillIcon.Check,
            HistoryGlobalPillKind.BisectBad or HistoryGlobalPillKind.BisectFirstBad => HistoryGlobalPillIcon.Close,
            HistoryGlobalPillKind.BisectTesting => HistoryGlobalPillIcon.Bisect,
            _ => HistoryGlobalPillIcon.None,
        };
    }
}
