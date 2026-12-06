using cGitDiff.Core.Git;

namespace cGitDiff.Core.History;

public sealed partial class HistoryCommitStore
{
    private const int GrowthFactor = 2;

    private void AppendOne(HistoryCommitHeader header)
    {
        int index = count;

        if (!indexById.TryAdd(header.Id, index))
        {
            return;
        }

        EnsureCommitCapacity(index + 1);
        ids[index] = header.Id;
        authorTimes[index] = header.AuthorTimeUnix;
        committerTimes[index] = header.CommitterTimeUnix;
        authorKeyOfCommit[index] = KeyOf(header.AuthorName, header.AuthorEmail);
        committerKeyOfCommit[index] = KeyOf(header.CommitterName, header.CommitterEmail);
        subjects[index] = header.Subject;
        parentStart[index] = slotCount;
        firstChildSlot[index] = NoSlot;

        foreach (GitObjectId parent in header.Parents)
        {
            AddParentSlot(index, parent);
        }

        count = index + 1;
        parentStart[count] = slotCount;
        ResolveWaitingChildren(index, header.Id);
    }

    private void AddParentSlot(int child, GitObjectId parent)
    {
        int slot = slotCount;
        EnsureSlotCapacity(slot + 1);
        slotCount = slot + 1;
        slotParentIds[slot] = parent;
        slotOwner[slot] = child;

        if (indexById.TryGetValue(parent, out int parentIndex))
        {
            slotParentIndex[slot] = parentIndex;
            slotNextSibling[slot] = firstChildSlot[parentIndex];
            firstChildSlot[parentIndex] = slot;
            ParentArrivedBeforeChild();
            return;
        }

        slotParentIndex[slot] = MissingParent;
        slotNextSibling[slot] = pendingChildSlots.GetValueOrDefault(parent, NoSlot);
        pendingChildSlots[parent] = slot;
        unresolvedSlots++;
    }

    private void ResolveWaitingChildren(int index, GitObjectId id)
    {
        if (!pendingChildSlots.Remove(id, out int head))
        {
            return;
        }

        firstChildSlot[index] = head;

        for (int slot = head; slot != NoSlot; slot = slotNextSibling[slot])
        {
            slotParentIndex[slot] = index;
            unresolvedSlots--;
        }
    }

    private int KeyOf(string name, string email)
    {
        if (authorKeys.TryGetValue((name, email), out int key))
        {
            return key;
        }

        key = authorNames.Count;
        authorNames.Add(name);
        authorEmails.Add(email);
        authorKeys[(name, email)] = key;
        return key;
    }

    private void EnsureCommitCapacity(int needed)
    {
        if (needed <= ids.Length)
        {
            return;
        }

        int capacity = GrowCapacity(ids.Length, needed);
        Array.Resize(ref ids, capacity);
        Array.Resize(ref authorTimes, capacity);
        Array.Resize(ref committerTimes, capacity);
        Array.Resize(ref authorKeyOfCommit, capacity);
        Array.Resize(ref committerKeyOfCommit, capacity);
        Array.Resize(ref subjects, capacity);
        Array.Resize(ref firstChildSlot, capacity);
        Array.Resize(ref parentStart, capacity + 1);
    }

    private void EnsureSlotCapacity(int needed)
    {
        if (needed <= slotParentIds.Length)
        {
            return;
        }

        int capacity = GrowCapacity(slotParentIds.Length, needed);
        Array.Resize(ref slotParentIds, capacity);
        Array.Resize(ref slotParentIndex, capacity);
        Array.Resize(ref slotOwner, capacity);
        Array.Resize(ref slotNextSibling, capacity);
    }

    private static int GrowCapacity(int current, int needed)
    {
        return Math.Max(current * GrowthFactor, needed);
    }
}
