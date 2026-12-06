using System.Globalization;
using System.Text;

namespace cGitDiff.Core.Diff;

/// <summary>Recognizes Git LFS pointer files, which stand in for the real content in the repository.</summary>
public static class DiffLfsPointers
{
    /// <summary>Real pointer files are about 130 bytes; anything much longer is the content itself.</summary>
    private const int MaxPointerLength = 1024;
    private const string PointerSignature = "version https://git-lfs.github.com/spec/";
    private const string SizePrefix = "size ";
    private const char LineFeed = '\n';

    private static readonly byte[] PointerSignatureBytes = Encoding.ASCII.GetBytes(PointerSignature);

    public static bool IsPointer(ReadOnlySpan<byte> content)
    {
        return content.Length <= MaxPointerLength && content.StartsWith(PointerSignatureBytes);
    }

    /// <summary>The size of the real content that a pointer states in its size line, or null when the line is missing.</summary>
    public static long? TryReadSize(ReadOnlySpan<byte> pointer)
    {
        foreach (string line in Encoding.ASCII.GetString(pointer).Split(LineFeed))
        {
            if (line.StartsWith(SizePrefix, StringComparison.Ordinal) && long.TryParse(line.AsSpan(SizePrefix.Length).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long size))
            {
                return size;
            }
        }

        return null;
    }

    /// <summary>True when a diff compares pointer text, which happens for the working tree as well as for commits.</summary>
    public static bool IsLfsDiff(DiffFile diff)
    {
        if (diff.IsBinary || diff.Hunks.Length == 0)
        {
            return false;
        }

        foreach (DiffLine line in diff.Hunks[0].Lines)
        {
            if (line.Kind != DiffLineKind.NoNewline)
            {
                return line.Text.StartsWith(PointerSignature, StringComparison.Ordinal);
            }
        }

        return false;
    }
}
