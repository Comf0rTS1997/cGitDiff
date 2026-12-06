using System.Collections.Immutable;
using cGitDiff.Core.Git;
using cGitDiff.Core.Stash;

namespace cGitDiff.Core.History;

public enum HistoryGlobalHitKind
{
    None,
    Node,
    Pill,
}

/// <summary>What sits under a point of the map: a node, or one pill of a label.</summary>
public readonly record struct HistoryGlobalHit(HistoryGlobalHitKind Kind, int Row, HistoryGlobalPill? Pill)
{
    public static HistoryGlobalHit None => default;
}

/// <summary>The facts a tooltip and the menus need about one node.</summary>
public sealed record HistoryGlobalNodeInfo(
    int Row,
    GitObjectId Id,
    string Subject,
    string AuthorName,
    long AuthorTimeUnix,
    int ParentCount,
    HistoryGlobalNodeClass Class,
    bool IsHead,
    ImmutableArray<HistoryGlobalPill> Pills,
    StashEntry? Stash,
    HistoryGlobalUncommitted Uncommitted);

public enum HistoryGlobalDirection
{
    Older,
    Newer,
    LaneAbove,
    LaneBelow,
}

public sealed partial class HistoryGlobalLayout
{
    private const int NeighborLaneSearchRows = 128;

    /// <summary>The node or pill under a world point, nodes winning over pills; pills only count while the labels are drawn.</summary>
    public HistoryGlobalHit HitTest(double x, double y, double slack, bool labelsVisible)
    {
        return HitTest(x, y, slack, labelsVisible, HistoryGlobalRevealFilter.All);
    }

    /// <summary>Like the plain hit test, but rows a replay has not revealed yet are not there to be hit.</summary>
    public HistoryGlobalHit HitTest(double x, double y, double slack, bool labelsVisible, HistoryGlobalRevealFilter reveal)
    {
        gate.EnterReadLock();

        try
        {
            if (rowCount == 0)
            {
                return HistoryGlobalHit.None;
            }

            int node = NodeAt(x, y, slack, reveal);

            if (node >= 0)
            {
                return new HistoryGlobalHit(HistoryGlobalHitKind.Node, node, null);
            }

            return labelsVisible ? PillAt(x, y, reveal) : HistoryGlobalHit.None;
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    public HistoryGlobalNodeInfo? Describe(int row)
    {
        gate.EnterReadLock();

        try
        {
            if ((uint)row >= (uint)rowCount)
            {
                return null;
            }

            GitObjectId id = store.IdOf(row);
            refs.StashById.TryGetValue(id, out StashEntry? stash);
            ImmutableArray<HistoryGlobalPill> pills = refs.PillsById.TryGetValue(id, out ImmutableArray<HistoryGlobalPill> found) ? found : [];

            return new HistoryGlobalNodeInfo(
                row,
                id,
                store.SubjectOf(row),
                store.AuthorNameOf(row),
                store.AuthorTimeOf(row),
                store.ParentCountOf(row),
                ClassOf(row),
                row == headRow,
                pills,
                stash,
                row == wipRow ? uncommitted : HistoryGlobalUncommitted.None);
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    /// <summary>The row next to this one in a direction, or -1 when there is none.</summary>
    public int FindNeighbor(int row, HistoryGlobalDirection direction)
    {
        gate.EnterReadLock();

        try
        {
            if ((uint)row >= (uint)rowCount)
            {
                return -1;
            }

            return direction switch
            {
                HistoryGlobalDirection.Older => Step(row, 1),
                HistoryGlobalDirection.Newer => Step(row, -1),
                HistoryGlobalDirection.LaneAbove => NearestInLane(row, nodeLane[row] - 1),
                _ => NearestInLane(row, nodeLane[row] + 1),
            };
        }
        finally
        {
            gate.ExitReadLock();
        }
    }

    /// <summary>The next row in a direction, jumping over the uncommitted row while it is empty.</summary>
    private int Step(int row, int direction)
    {
        int next = row + direction;

        if (IsHidden(next))
        {
            next += direction;
        }

        return next >= 0 && next < rowCount ? next : -1;
    }

    private int NearestInLane(int row, int lane)
    {
        if (lane < 0)
        {
            return -1;
        }

        for (int distance = 0; distance <= NeighborLaneSearchRows; distance++)
        {
            if (row - distance >= 0 && nodeLane[row - distance] == lane && !IsHidden(row - distance))
            {
                return row - distance;
            }

            if (row + distance < rowCount && nodeLane[row + distance] == lane && !IsHidden(row + distance))
            {
                return row + distance;
            }
        }

        return -1;
    }

    private int NodeAt(double x, double y, double slack, HistoryGlobalRevealFilter reveal)
    {
        double reach = HistoryGlobalMetrics.NodeRadius + slack;
        int best = -1;
        double bestDistance = reach * reach;

        for (int row = FirstRowAtMost(x + reach); row < rowCount && columnX[row] >= x - reach; row++)
        {
            if (IsHidden(row) || !reveal.ShowsRow(row))
            {
                continue;
            }

            double dx = columnX[row] - x;
            double dy = LaneY(nodeLane[row]) - y;
            double distance = (dx * dx) + (dy * dy);

            if (distance <= bestDistance)
            {
                best = row;
                bestDistance = distance;
            }
        }

        return best;
    }

    private HistoryGlobalHit PillAt(double x, double y, HistoryGlobalRevealFilter reveal)
    {
        int firstRow = FirstRowAtMost(x + HistoryGlobalMetrics.LabelInset);
        int lastRow = FirstRowBelow(x - maxLabelReach) - 1;

        for (int index = LowerBoundLabel(firstRow); index < labelCount && labelRows[index] <= lastRow; index++)
        {
            HistoryGlobalPill? pill = reveal.ShowsRow(labelRows[index]) ? PillIn(index, x, y) : null;

            if (pill is not null)
            {
                return new HistoryGlobalHit(HistoryGlobalHitKind.Pill, labelRows[index], pill);
            }
        }

        return HistoryGlobalHit.None;
    }

    private HistoryGlobalPill? PillIn(int index, double x, double y)
    {
        int row = labelRows[index];
        double nodeY = LaneY(nodeLane[row]);
        bool below = labelBand[index] > nodeLane[row];
        double top = below
            ? nodeY + HistoryGlobalMetrics.NodeRadius + HistoryGlobalMetrics.LabelLift
            : nodeY - HistoryGlobalMetrics.NodeRadius - HistoryGlobalMetrics.LabelLift - HistoryGlobalMetrics.LabelHeight;

        if (y < top || y > top + HistoryGlobalMetrics.LabelHeight)
        {
            return null;
        }

        double cursor = columnX[row] + labelFrom[index];

        foreach (HistoryGlobalPill pill in labelPills[index])
        {
            double width = HistoryGlobalPillMetrics.WidthOf(pill, measurer);

            if (x >= cursor && x <= cursor + width)
            {
                return pill;
            }

            cursor += width + HistoryGlobalMetrics.PillGap;
        }

        return null;
    }
}
