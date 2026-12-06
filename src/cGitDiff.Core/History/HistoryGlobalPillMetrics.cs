namespace cGitDiff.Core.History;

/// <summary>The one place that decides how wide a pill and a label are, so the layout and the canvas agree.</summary>
public static class HistoryGlobalPillMetrics
{
    public static double TextWidthOf(HistoryGlobalPill pill, IHistoryGlobalTextMeasurer measurer)
    {
        return Math.Min(measurer.Measure(pill.Text), HistoryGlobalMetrics.MaxPillTextWidth);
    }

    public static double WidthOf(HistoryGlobalPill pill, IHistoryGlobalTextMeasurer measurer)
    {
        int icons = (HistoryGlobalPillIcons.Of(pill.Kind) == HistoryGlobalPillIcon.None ? 0 : 1) + (pill.HasSyncedRemote ? 1 : 0);
        return TextWidthOf(pill, measurer) + HistoryGlobalMetrics.PillTextPadding + (icons * HistoryGlobalMetrics.PillIconWidth);
    }

    public static double LabelWidthOf(System.Collections.Immutable.ImmutableArray<HistoryGlobalPill> pills, IHistoryGlobalTextMeasurer measurer)
    {
        double width = 0;

        for (int i = 0; i < pills.Length; i++)
        {
            width += WidthOf(pills[i], measurer) + (i > 0 ? HistoryGlobalMetrics.PillGap : 0);
        }

        return width;
    }
}
