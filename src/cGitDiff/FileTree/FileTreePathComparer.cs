namespace cGitDiff.FileTree;

/// <summary>Orders paths case-insensitively with the folder separator lowest, so every folder's files stay together.</summary>
public sealed class FileTreePathComparer : IComparer<string>
{
    private const char Separator = '/';
    private const char LowestChar = '\u0001';

    public static FileTreePathComparer Instance { get; } = new();

    public int Compare(string? left, string? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null)
        {
            return -1;
        }

        if (right is null)
        {
            return 1;
        }

        int length = Math.Min(left.Length, right.Length);

        for (int i = 0; i < length; i++)
        {
            int difference = Fold(left[i]).CompareTo(Fold(right[i]));

            if (difference != 0)
            {
                return difference;
            }
        }

        int byLength = left.Length.CompareTo(right.Length);
        return byLength != 0 ? byLength : string.CompareOrdinal(left, right);
    }

    private static char Fold(char c)
    {
        return c == Separator ? LowestChar : char.ToUpperInvariant(c);
    }
}
