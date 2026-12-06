using cGitDiff.Core.History;

namespace cGitDiff.History;

public sealed partial class HistoryGlobalViewModel
{
    private static readonly TimeSpan ReplayTooltipInterval = TimeSpan.FromMilliseconds(150);

    private int replayTooltipRow = NoRow;
    private long replayTooltipStamp;
    private HistoryGlobalTooltip? replayTooltip;

    /// <summary>Follows the newest shown commit with the camera and shows its tooltip; eased while playing, at once after a seek.</summary>
    internal void UpdateReplayFrame(TimeSpan elapsed, bool eased)
    {
        int row = NewestShownRow();

        if (row == NoRow)
        {
            ForgetReplayTooltip();
            return;
        }

        FollowRow(row, elapsed, eased && !snapFollow);
        snapFollow = false;
        UpdateReplayTooltip(row, !eased);
    }

    /// <summary>Re-focus during a replay centres the newest commit and lets the camera follow again.</summary>
    private void RefocusReplay()
    {
        followSuspended = false;
        int row = NewestShownRow();

        if (row != NoRow && layout is not null && layout.TryGetPosition(row, out double x, out double y))
        {
            Camera.CenterOn(x, y);
        }
    }

    /// <summary>The revealed row that came last and is on the map, since the uncommitted row stays out of sight while the worktree is clean.</summary>
    private int NewestShownRow()
    {
        if (reveal is not { Count: > 0 } shown || layout is null)
        {
            return NoRow;
        }

        for (int rank = shown.Count - 1; rank >= 0; rank--)
        {
            int row = shown.Plan.RowAt(rank);

            if (!IsRowUnseen(layout, row))
            {
                return row;
            }
        }

        return NoRow;
    }

    private static bool IsRowUnseen(HistoryGlobalLayout target, int row)
    {
        return target.Uncommitted.Count == 0 && target.Describe(row) is { Class: HistoryGlobalNodeClass.Uncommitted };
    }

    private void FollowRow(int row, TimeSpan elapsed, bool eased)
    {
        if (followSuspended || Camera.IsFit || layout is null || !layout.TryGetPosition(row, out double x, out double y))
        {
            return;
        }

        (double dx, double dy) = HistoryGlobalReplayFollow.Needed(Camera.ScreenX(x), Camera.ScreenY(y), Camera.ViewWidth, Camera.ViewHeight);

        if (dx == 0 && dy == 0)
        {
            return;
        }

        Camera.PanBy(eased ? HistoryGlobalReplayFollow.Step(dx, elapsed) : dx, eased ? HistoryGlobalReplayFollow.Step(dy, elapsed) : dy);
    }

    /// <summary>A clock frame changes the tooltip at most every 150 ms; a seek, step or pause, or a commit that is no longer shown, changes it at once.</summary>
    private void UpdateReplayTooltip(int row, bool immediate)
    {
        if (layout is null || reveal is not { } shown)
        {
            return;
        }

        bool isStale = replayTooltipRow == NoRow || shown.Plan.RankOf(replayTooltipRow) >= shown.Count;
        bool isDue = isStale || immediate || time.GetElapsedTime(replayTooltipStamp) >= ReplayTooltipInterval;

        if (row != replayTooltipRow && isDue)
        {
            replayTooltipRow = row;
            replayTooltip = BuildTooltip(layout, row);
            replayTooltipStamp = time.GetTimestamp();
        }

        PlaceReplayTooltip();
    }

    /// <summary>The tooltip hangs on the newest node, which the camera keeps in view, whichever commit its text is about.</summary>
    private void PlaceReplayTooltip()
    {
        int row = NewestShownRow();

        if (replayTooltipRow == NoRow || row == NoRow || layout is null || !layout.TryGetPosition(row, out double x, out double y))
        {
            return;
        }

        AnchorTooltip(row);
        bool isOnScreen = Camera.ScreenX(x) >= 0 && Camera.ScreenX(x) <= Camera.ViewWidth && Camera.ScreenY(y) >= 0 && Camera.ScreenY(y) <= Camera.ViewHeight;
        Tooltip = isOnScreen ? replayTooltip : null;
    }

    private void ForgetReplayTooltip()
    {
        replayTooltipRow = NoRow;
        replayTooltip = null;
        tooltipRow = NoRow;
        Tooltip = null;
    }
}
