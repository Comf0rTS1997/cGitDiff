using System.Numerics;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

public sealed partial class HistoryGraphLayout
{
    private const int NoLane = -1;
    private const int BehindLane = -2;
    private const int DroppedLane = -3;
    private const int InitialParentScratch = 8;
    private const ulong OneBit = 1UL;

    private readonly int maxLanes;
    private readonly ulong allLanesMask;
    private readonly GitObjectId[] laneExpected;
    private readonly int[] laneLastNodeRow;
    private readonly HashSet<GitObjectId> cutExpected = [];

    private ulong activeMask;
    private int[] parentLanes = new int[InitialParentScratch];

    private void LayoutRow(HistoryCommitStore store, int row)
    {
        GitObjectId id = store.IdOf(row);
        ReadOnlySpan<GitObjectId> parents = store.ParentIdsOf(row);
        ulong before = activeMask;
        ulong matches = FindLanesExpecting(id);
        int firstMatch = matches == 0 ? NoLane : BitOperations.TrailingZeroCount(matches);
        bool resumes = cutExpected.Count > 0 && cutExpected.Remove(id);

        EnsureParentScratch(parents.Length);
        ulong protectedLanes = PlanExistingParentLanes(store, row, parents);
        int needed = CountUnassigned(parents.Length) + (firstMatch == NoLane ? 1 : 0);
        ulong available = MakeRoom(before, matches, firstMatch, protectedLanes, needed, parents.Length, out ulong cut);
        int nodeLane = firstMatch != NoLane ? firstMatch : TakeLane(ref available);
        ulong allocated = AllocateParentLanes(parents.Length, ref available);

        EmitLaneSegments(before, matches, cut, nodeLane, resumes);
        activeMask = before & ~matches & ~cut;
        RememberCutLanes(cut);
        FollowParents(parents, row, nodeLane, allocated);

        nodeLanes[row] = (ushort)nodeLane;
        nodeColours[row] = (byte)(nodeLane % HistoryGraphLayoutOptions.LaneColourCount);
        laneLastNodeRow[nodeLane] = row;
        UpdateLaneCount(before | activeMask | (OneBit << nodeLane));
        FinishRow(parents.Length > 1);
    }

    private ulong FindLanesExpecting(GitObjectId id)
    {
        ulong found = 0;

        for (ulong mask = activeMask; mask != 0; mask &= mask - 1)
        {
            int lane = BitOperations.TrailingZeroCount(mask);

            if (laneExpected[lane].Equals(id))
            {
                found |= OneBit << lane;
            }
        }

        return found;
    }

    private int FindLaneExpecting(GitObjectId id)
    {
        ulong found = FindLanesExpecting(id);
        return found == 0 ? NoLane : BitOperations.TrailingZeroCount(found);
    }

    private void EnsureParentScratch(int parentCount)
    {
        if (parentLanes.Length < parentCount)
        {
            parentLanes = new int[Math.Max(parentCount, parentLanes.Length * GrowthFactor)];
        }
    }

    private ulong PlanExistingParentLanes(HistoryCommitStore store, int row, ReadOnlySpan<GitObjectId> parents)
    {
        ulong protectedLanes = 0;

        for (int k = 0; k < parents.Length; k++)
        {
            int lane = PlanParentLane(store, row, parents[k], k);
            parentLanes[k] = lane;

            if (lane >= 0)
            {
                protectedLanes |= OneBit << lane;
            }
        }

        return protectedLanes;
    }

    private int PlanParentLane(HistoryCommitStore store, int row, GitObjectId parent, int position)
    {
        if (!store.IsIndexOrderTopological && store.TryGetIndex(parent, out int parentRow) && parentRow < row)
        {
            return BehindLane;
        }

        return position == 0 ? NoLane : FindLaneExpecting(parent);
    }

    private int CountUnassigned(int parentCount)
    {
        int unassigned = 0;

        for (int k = 1; k < parentCount; k++)
        {
            if (parentLanes[k] == NoLane)
            {
                unassigned++;
            }
        }

        return unassigned;
    }

    private ulong MakeRoom(ulong before, ulong matches, int firstMatch, ulong protectedLanes, int needed, int parentCount, out ulong cut)
    {
        ulong available = allLanesMask & ~before;
        cut = 0;

        while (needed > BitOperations.PopCount(available))
        {
            int victim = FindIdleLane(before & ~matches & ~protectedLanes & ~cut);

            if (victim == NoLane)
            {
                break;
            }

            cut |= OneBit << victim;
            available |= OneBit << victim;
            CutLaneCount++;
        }

        if (needed > BitOperations.PopCount(available))
        {
            ulong nodeBit = firstMatch == NoLane ? 0 : OneBit << firstMatch;
            available |= matches & ~nodeBit;
        }

        if (firstMatch == NoLane && available == 0)
        {
            CutLaneForNode(before, parentCount, ref cut, ref available);
        }

        return available;
    }

    // Every lane waits for a parent of this very commit, so one of them is given up and its edge is drawn as a stub.
    private void CutLaneForNode(ulong before, int parentCount, ref ulong cut, ref ulong available)
    {
        int victim = FindIdleLane(before & ~cut);

        if (victim == NoLane)
        {
            return;
        }

        cut |= OneBit << victim;
        available |= OneBit << victim;
        CutLaneCount++;

        for (int k = 0; k < parentCount; k++)
        {
            if (parentLanes[k] == victim)
            {
                parentLanes[k] = DroppedLane;
            }
        }
    }

    private int FindIdleLane(ulong candidates)
    {
        int victim = NoLane;

        for (ulong mask = candidates; mask != 0; mask &= mask - 1)
        {
            int lane = BitOperations.TrailingZeroCount(mask);

            if (victim == NoLane || laneLastNodeRow[lane] < laneLastNodeRow[victim])
            {
                victim = lane;
            }
        }

        return victim;
    }

    private static int TakeLane(ref ulong available)
    {
        if (available == 0)
        {
            return NoLane;
        }

        int lane = BitOperations.TrailingZeroCount(available);
        available &= available - 1;
        return lane;
    }

    private ulong AllocateParentLanes(int parentCount, ref ulong available)
    {
        ulong allocated = 0;

        for (int k = 1; k < parentCount; k++)
        {
            if (parentLanes[k] != NoLane)
            {
                continue;
            }

            int lane = TakeLane(ref available);
            parentLanes[k] = lane;

            if (lane != NoLane)
            {
                allocated |= OneBit << lane;
            }
        }

        return allocated;
    }

    private void EmitLaneSegments(ulong before, ulong matches, ulong cut, int nodeLane, bool resumes)
    {
        for (ulong mask = before; mask != 0; mask &= mask - 1)
        {
            int lane = BitOperations.TrailingZeroCount(mask);
            ulong bit = OneBit << lane;

            if ((matches & bit) != 0)
            {
                AddSegment(lane, nodeLane, HistoryGraphSegmentKind.Incoming, lane);
            }
            else if ((cut & bit) != 0)
            {
                AddSegment(lane, lane, HistoryGraphSegmentKind.CollapsedEnd, lane);
            }
            else
            {
                AddSegment(lane, lane, HistoryGraphSegmentKind.Through, lane);
            }
        }

        if (resumes)
        {
            AddSegment(nodeLane, nodeLane, HistoryGraphSegmentKind.CollapsedResume, nodeLane);
        }
    }

    private void RememberCutLanes(ulong cut)
    {
        for (ulong mask = cut; mask != 0; mask &= mask - 1)
        {
            int lane = BitOperations.TrailingZeroCount(mask);

            if (FindLaneExpecting(laneExpected[lane]) == NoLane)
            {
                cutExpected.Add(laneExpected[lane]);
            }
        }
    }

    private void FollowParents(ReadOnlySpan<GitObjectId> parents, int row, int nodeLane, ulong allocated)
    {
        if (parents.Length == 0)
        {
            return;
        }

        FollowFirstParent(parents[0], row, nodeLane);

        for (int k = 1; k < parents.Length; k++)
        {
            int lane = parentLanes[k];

            if (lane is BehindLane or DroppedLane)
            {
                AddSegment(nodeLane, nodeLane, HistoryGraphSegmentKind.CollapsedStart, nodeLane);
                continue;
            }

            if (lane == NoLane)
            {
                cutExpected.Add(parents[k]);
                AddSegment(nodeLane, nodeLane, HistoryGraphSegmentKind.CollapsedStart, nodeLane);
                continue;
            }

            AddSegment(nodeLane, lane, HistoryGraphSegmentKind.Outgoing, lane);

            if ((allocated & (OneBit << lane)) != 0)
            {
                Activate(lane, parents[k], row);
            }
        }
    }

    private void FollowFirstParent(GitObjectId parent, int row, int nodeLane)
    {
        if (parentLanes[0] == BehindLane)
        {
            AddSegment(nodeLane, nodeLane, HistoryGraphSegmentKind.CollapsedStart, nodeLane);
            return;
        }

        Activate(nodeLane, parent, row);
        AddSegment(nodeLane, nodeLane, HistoryGraphSegmentKind.Outgoing, nodeLane);
    }

    private void Activate(int lane, GitObjectId expected, int row)
    {
        laneExpected[lane] = expected;
        laneLastNodeRow[lane] = row;
        activeMask |= OneBit << lane;
    }

    private void UpdateLaneCount(ulong usedLanes)
    {
        laneCount = Math.Max(laneCount, 64 - BitOperations.LeadingZeroCount(usedLanes));
    }
}
