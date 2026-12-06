namespace cGitDiff.Core.History;

public sealed partial class HistoryGlobalLayout
{
    private const int BandCount = HistoryGlobalMetrics.MaxLanes + 2;
    private const int LabelSpotCount = 4;

    private readonly double[] labelEnd = new double[BandCount];
    private readonly double[] bendEnd = new double[BandCount];

    private double[] columnX = [];
    private double previousDistance;
    private int labelCursor;
    private double minX;
    private double maxX;
    private double maxLabelReach;
    private int labelBelowBand;

    private void InitializeColumns()
    {
        columnX = new double[InitialRows];
        ResetColumnState();
    }

    private void ResetColumnState()
    {
        Array.Fill(labelEnd, double.NegativeInfinity);
        Array.Fill(bendEnd, double.NegativeInfinity);
        previousDistance = -HistoryGlobalMetrics.ColumnWidth;
        labelCursor = 0;
        minX = 0;
        maxX = 0;
        maxLabelReach = HistoryGlobalMetrics.ColumnWidth;
        labelBelowBand = -1;
    }

    /// <summary>Places every column again from the newest; only needed when a label gets wider or narrower.</summary>
    private void RelayoutColumns()
    {
        ResetColumnState();

        for (int row = 0; row < rowCount; row++)
        {
            PlaceColumn(row);
        }

        RebuildSpans();
    }

    /// <summary>Puts a row's column left of the newer one so its curves and label clear what is placed, which never moves a placed column.</summary>
    private void PlaceColumn(int row)
    {
        double dx = HistoryGlobalMetrics.ColumnWidth;
        double gap = HistoryGlobalMetrics.LabelGap;
        ReadOnlySpan<byte> rowBends = bends.AsSpan(bendStart[row], bendStart[row + 1] - bendStart[row]);
        double distance = previousDistance + dx;

        foreach (byte bend in rowBends)
        {
            (_, double to) = BendSpan(bend, dx);
            distance = Math.Max(distance, labelEnd[bend & BandMask] + gap + to);
        }

        bool hasLabel = labelCursor < labelCount && labelRows[labelCursor] == row;

        if (hasLabel)
        {
            distance = Math.Max(distance, PlaceLabel(row, rowBends, dx));
        }

        distance = Math.Round(distance);

        foreach (byte bend in rowBends)
        {
            (double from, _) = BendSpan(bend, dx);
            bendEnd[bend & BandMask] = Math.Max(bendEnd[bend & BandMask], distance - from);
        }

        if (hasLabel)
        {
            labelEnd[labelBand[labelCursor]] = Math.Max(labelEnd[labelBand[labelCursor]], distance - labelFrom[labelCursor]);
            RecordLabelExtent(-distance);
            labelCursor++;
        }

        columnX[row] = -distance;
        previousDistance = distance;
        minX = Math.Min(minX, -distance - dx);
        maxX = Math.Max(maxX, -distance + dx);
    }

    /// <summary>Chooses the strip for the label and returns the smallest distance that keeps it clear of what is placed.</summary>
    private double PlaceLabel(int row, ReadOnlySpan<byte> rowBends, double dx)
    {
        int lane = nodeLane[row];
        double width = labelWidth[labelCursor];
        (int band, double from) = ChooseLabelSpot(lane, width, rowBends, dx);
        labelBand[labelCursor] = (byte)band;
        labelFrom[labelCursor] = from;

        if (band > lane)
        {
            labelBelowBand = Math.Max(labelBelowBand, band);
        }

        double blocked = Math.Max(labelEnd[band], bendEnd[band]);
        return blocked + HistoryGlobalMetrics.LabelGap + from + width;
    }

    private static (int Band, double From) ChooseLabelSpot(int lane, double width, ReadOnlySpan<byte> rowBends, double dx)
    {
        double inset = -HistoryGlobalMetrics.LabelInset;
        double beyondCurves = dx + HistoryGlobalMetrics.LabelGap;

        for (int spot = 0; spot < LabelSpotCount - 1; spot++)
        {
            (int band, double from) = SpotOf(spot, lane, inset, beyondCurves);

            if (IsFree(band, from, width, rowBends, dx))
            {
                return (band, from);
            }
        }

        return SpotOf(LabelSpotCount - 1, lane, inset, beyondCurves);
    }

    private static (int Band, double From) SpotOf(int spot, int lane, double inset, double beyondCurves)
    {
        return spot switch
        {
            0 => (lane, inset),
            1 => (lane + 1, inset),
            2 => (lane, beyondCurves),
            _ => (lane + 1, beyondCurves),
        };
    }

    private static bool IsFree(int band, double from, double width, ReadOnlySpan<byte> rowBends, double dx)
    {
        foreach (byte bend in rowBends)
        {
            if ((bend & BandMask) != band)
            {
                continue;
            }

            // A bottom curve covers -dx..0 and a top curve 0..dx around the node.
            (double curveFrom, double curveTo) = (bend & TopBendFlag) != 0 ? (0d, dx) : (-dx, 0d);

            if (curveFrom < from + width && from < curveTo)
            {
                return false;
            }
        }

        return true;
    }

    private static (double From, double To) BendSpan(byte bend, double dx)
    {
        return (bend & TopBendFlag) != 0 ? (0d, dx) : (-dx, 0d);
    }

    private void RecordLabelExtent(double x)
    {
        double right = x + labelFrom[labelCursor] + labelWidth[labelCursor];
        maxX = Math.Max(maxX, right);
        maxLabelReach = Math.Max(maxLabelReach, labelFrom[labelCursor] + labelWidth[labelCursor]);
    }
}
