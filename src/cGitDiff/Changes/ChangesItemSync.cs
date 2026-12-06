namespace cGitDiff.Changes;

/// <summary>Brings the bound rows to the wanted rows with as few collection changes as possible, so a refresh does not throw the list's scroll position away.</summary>
public static class ChangesItemSync
{
    /// <summary>Above this many added or removed rows one reset is cheaper for the list than many single changes.</summary>
    public const int MaxIncrementalEdits = 64;

    public static void Apply(ChangesItemCollection target, IReadOnlyList<ChangesListItem> next)
    {
        if (target.Count == 0 || Math.Abs(target.Count - next.Count) > MaxIncrementalEdits)
        {
            target.ReplaceAll(next);
            return;
        }

        HashSet<string> wanted = [.. next.Select(item => item.RowKey)];
        HashSet<string> present = [.. target.Select(item => item.RowKey)];
        int stale = target.Count(item => !wanted.Contains(item.RowKey));
        int missing = next.Count(item => !present.Contains(item.RowKey));

        if (stale + missing > MaxIncrementalEdits)
        {
            target.ReplaceAll(next);
            return;
        }

        for (int i = target.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(target[i].RowKey))
            {
                target.RemoveAt(i);
            }
        }

        for (int i = 0; i < next.Count; i++)
        {
            Place(target, next[i], i);
        }
    }

    private static void Place(ChangesItemCollection target, ChangesListItem wanted, int index)
    {
        if (index < target.Count && target[index].RowKey == wanted.RowKey)
        {
            Refresh(target, wanted, index);
            return;
        }

        int found = IndexOfKey(target, wanted.RowKey, index + 1);

        if (found < 0)
        {
            target.Insert(index, wanted);
            return;
        }

        target.Move(found, index);
        Refresh(target, wanted, index);
    }

    private static void Refresh(ChangesItemCollection target, ChangesListItem wanted, int index)
    {
        if (!target[index].HasSameContent(wanted))
        {
            target[index] = wanted;
        }
    }

    private static int IndexOfKey(ChangesItemCollection target, string key, int from)
    {
        for (int i = from; i < target.Count; i++)
        {
            if (target[i].RowKey == key)
            {
                return i;
            }
        }

        return -1;
    }
}
