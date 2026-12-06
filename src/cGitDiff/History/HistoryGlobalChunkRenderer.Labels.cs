using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.History;

namespace cGitDiff.History;

public sealed partial class HistoryGlobalChunkRenderer
{
    private const double PillPadding = 8;
    private const double LabelDimOpacity = 0.35;
    private const double PillStrokeThickness = 1;

    private void DrawLabels(DrawingContext context, HistoryGlobalDrawList list, Rect chunk, double pixelsPerDip)
    {
        foreach (HistoryGlobalLabelDraw label in list.Labels)
        {
            if (label.Left < chunk.Left || label.Left >= chunk.Right)
            {
                continue;
            }

            bool dimmed = list.IsSearching && !label.IsHit;

            if (dimmed)
            {
                context.PushOpacity(LabelDimOpacity);
            }

            DrawLabel(context, label, pixelsPerDip);

            if (dimmed)
            {
                context.Pop();
            }
        }
    }

    private void DrawLabel(DrawingContext context, HistoryGlobalLabelDraw label, double pixelsPerDip)
    {
        double x = label.Left;
        double middle = label.Top + (HistoryGlobalMetrics.LabelHeight / 2);

        foreach (HistoryGlobalPill pill in label.Pills)
        {
            double width = HistoryGlobalPillMetrics.WidthOf(pill, text);
            DrawPill(context, pill, new Rect(x, label.Top, width, HistoryGlobalMetrics.LabelHeight), middle, pixelsPerDip);
            x += width + HistoryGlobalMetrics.PillGap;
        }

        if (label.IsHit)
        {
            double extent = Math.Max(0, x - HistoryGlobalMetrics.PillGap - label.Left);
            var ring = new Rect(label.Left, label.Top, extent, HistoryGlobalMetrics.LabelHeight);
            context.DrawRoundedRectangle(null, FrozenPen(palette.SearchHit, MarkerRingThickness, null), ring, HistoryGlobalMetrics.LabelHeight / 2, HistoryGlobalMetrics.LabelHeight / 2);
        }
    }

    private void DrawPill(DrawingContext context, HistoryGlobalPill pill, Rect bounds, double middle, double pixelsPerDip)
    {
        (Brush? fill, Pen? border, Brush textBrush) = StyleOf(pill);
        double radius = bounds.Height / 2;
        context.DrawRoundedRectangle(fill, border, bounds, radius, radius);
        double textX = bounds.Left + PillPadding;
        HistoryGlobalPillIcon icon = HistoryGlobalPillIcons.Of(pill.Kind);

        if (icon != HistoryGlobalPillIcon.None)
        {
            DrawIcon(context, icon, textX, middle, textBrush);
            textX += HistoryGlobalMetrics.PillIconWidth;
        }

        string shown = text.Fit(pill.Text, HistoryGlobalMetrics.MaxPillTextWidth);
        DrawText(context, shown, textX, middle, textBrush, pixelsPerDip);

        if (pill.HasSyncedRemote)
        {
            double cloudX = textX + HistoryGlobalPillMetrics.TextWidthOf(pill, text) + HistoryGlobalMetrics.PillIconGap;
            DrawIcon(context, HistoryGlobalPillIcon.Cloud, cloudX, middle, textBrush);
        }
    }

    private void DrawText(DrawingContext context, string value, double x, double middle, Brush brush, double pixelsPerDip)
    {
        GlyphRun? run = text.CreateText(value, x, middle, pixelsPerDip);

        if (run is not null)
        {
            context.DrawGlyphRun(brush, run);
        }
    }

    private static void DrawIcon(DrawingContext context, HistoryGlobalPillIcon icon, double x, double middle, Brush brush)
    {
        if (HistoryGlobalPillArt.Of(icon) is not { } geometry)
        {
            return;
        }

        double scale = HistoryGlobalMetrics.PillIconSize / HistoryGlobalPillArt.GridSize;
        context.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, middle - (HistoryGlobalMetrics.PillIconSize / 2)));
        context.DrawGeometry(null, FrozenPen(brush, HistoryGlobalPillArt.StrokeUnits, null), geometry);
        context.Pop();
    }

    private (Brush? Fill, Pen? Border, Brush Text) StyleOf(HistoryGlobalPill pill)
    {
        return pill.Kind switch
        {
            HistoryGlobalPillKind.CurrentBranch or HistoryGlobalPillKind.DetachedHead => (palette.PillAccent, null, palette.TextOnAccent),
            HistoryGlobalPillKind.LocalBranch => (palette.PillSoftAccent, null, palette.PillAccentText),
            HistoryGlobalPillKind.RemoteBranch or HistoryGlobalPillKind.Overflow => (palette.PillNeutral, null, palette.TextSecondary),
            HistoryGlobalPillKind.Tag => (null, FrozenPen(palette.PillStroke, PillStrokeThickness, null), palette.TextSecondary),
            HistoryGlobalPillKind.OtherWorktree => (palette.PillWarningFill, null, palette.PillWarningText),
            HistoryGlobalPillKind.Stash => (palette.PillStashFill, null, palette.TextSecondary),
            HistoryGlobalPillKind.BisectGood => (palette.BisectGoodFill, null, palette.BisectGoodText),
            HistoryGlobalPillKind.BisectBad or HistoryGlobalPillKind.BisectFirstBad => (palette.BisectBadFill, null, palette.BisectBadText),
            HistoryGlobalPillKind.BisectTesting => (palette.BisectTestingFill, null, palette.BisectTestingText),
            HistoryGlobalPillKind.BisectSkipped => (palette.BisectSkippedFill, null, palette.BisectSkippedText),
            _ => (palette.PillUncommittedFill, FrozenPen(palette.NodeBrush(HistoryGlobalNodeClass.Uncommitted), PillStrokeThickness, HistoryGlobalDashes.Uncommitted), palette.PillAccentText),
        };
    }
}
