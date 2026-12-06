namespace cGitDiff.Core.Diff;

/// <summary>Which items of two sequences a shortest edit script removes from the first and adds to the second.</summary>
internal readonly record struct DiffEditScript(bool[] Deleted, bool[] Inserted);

/// <summary>Myers' O(ND) shortest edit script over integer ids, with a cap on the edit distance so a pathological pair stays cheap.</summary>
internal static class DiffMyers
{
    private const int RoundSlack = 1;

    public static DiffEditScript Compute(ReadOnlySpan<int> first, ReadOnlySpan<int> second, int maxEditDistance)
    {
        var deleted = new bool[first.Length];
        var inserted = new bool[second.Length];
        int prefix = CommonPrefix(first, second);
        int suffix = CommonSuffix(first[prefix..], second[prefix..]);
        ReadOnlySpan<int> a = first[prefix..(first.Length - suffix)];
        ReadOnlySpan<int> b = second[prefix..(second.Length - suffix)];

        if (a.IsEmpty || b.IsEmpty || !TryFindScript(a, b, maxEditDistance, prefix, deleted, inserted))
        {
            MarkAll(deleted, prefix, a.Length);
            MarkAll(inserted, prefix, b.Length);
        }

        return new DiffEditScript(deleted, inserted);
    }

    private static int CommonPrefix(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
    {
        int length = Math.Min(a.Length, b.Length);
        int index = 0;

        while (index < length && a[index] == b[index])
        {
            index++;
        }

        return index;
    }

    private static int CommonSuffix(ReadOnlySpan<int> a, ReadOnlySpan<int> b)
    {
        int length = Math.Min(a.Length, b.Length);
        int count = 0;

        while (count < length && a[a.Length - 1 - count] == b[b.Length - 1 - count])
        {
            count++;
        }

        return count;
    }

    private static void MarkAll(bool[] flags, int start, int count)
    {
        for (int i = 0; i < count; i++)
        {
            flags[start + i] = true;
        }
    }

    private static bool TryFindScript(ReadOnlySpan<int> a, ReadOnlySpan<int> b, int maxEditDistance, int offset, bool[] deleted, bool[] inserted)
    {
        int n = a.Length;
        int m = b.Length;
        int max = Math.Min(n + m, maxEditDistance);
        int origin = max + RoundSlack;
        var v = new int[(2 * max) + (2 * RoundSlack) + 1];
        var trace = new List<int[]>(max + 1);

        for (int d = 0; d <= max; d++)
        {
            trace.Add(Snapshot(v, origin, d));

            for (int k = -d; k <= d; k += 2)
            {
                int x = StartX(v, origin, d, k);
                int y = x - k;

                while (x < n && y < m && a[x] == b[y])
                {
                    x++;
                    y++;
                }

                v[origin + k] = x;

                if (x >= n && y >= m)
                {
                    Backtrack(trace, d, n, m, offset, deleted, inserted);
                    return true;
                }
            }
        }

        return false;
    }

    private static int StartX(int[] v, int origin, int d, int k)
    {
        bool down = k == -d || (k != d && v[origin + k - 1] < v[origin + k + 1]);
        return down ? v[origin + k + 1] : v[origin + k - 1] + 1;
    }

    private static int[] Snapshot(int[] v, int origin, int d)
    {
        var copy = new int[(2 * d) + (2 * RoundSlack) + 1];
        Array.Copy(v, origin - d - RoundSlack, copy, 0, copy.Length);
        return copy;
    }

    private static void Backtrack(List<int[]> trace, int distance, int n, int m, int offset, bool[] deleted, bool[] inserted)
    {
        int x = n;
        int y = m;

        for (int d = distance; d > 0; d--)
        {
            int[] before = trace[d];
            int k = x - y;
            bool down = k == -d || (k != d && Read(before, d, k - 1) < Read(before, d, k + 1));
            int previousK = down ? k + 1 : k - 1;
            int previousX = Read(before, d, previousK);
            int previousY = previousX - previousK;

            while (x > previousX && y > previousY)
            {
                x--;
                y--;
            }

            if (down)
            {
                inserted[offset + previousY] = true;
            }
            else
            {
                deleted[offset + previousX] = true;
            }

            x = previousX;
            y = previousY;
        }
    }

    private static int Read(int[] snapshot, int d, int k)
    {
        return snapshot[k + d + RoundSlack];
    }
}
