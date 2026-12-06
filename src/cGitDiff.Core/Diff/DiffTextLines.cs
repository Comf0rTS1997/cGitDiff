using System.Text.Unicode;

namespace cGitDiff.Core.Diff;

/// <summary>The lines of a text file; a carriage return before the line feed stays in the line, as in git's own diff output.</summary>
internal sealed record DiffTextLines(string[] Lines, bool EndsWithNewline, bool HasInvalidEncoding)
{
    private const byte LineFeed = (byte)'\n';

    public static DiffTextLines Split(ReadOnlySpan<byte> content)
    {
        var lines = new List<string>();
        bool invalid = !Utf8.IsValid(content);
        ReadOnlySpan<byte> rest = content;

        while (!rest.IsEmpty)
        {
            int index = rest.IndexOf(LineFeed);
            ReadOnlySpan<byte> line = index < 0 ? rest : rest[..index];
            lines.Add(DiffText.Decode(line));
            rest = index < 0 ? default : rest[(index + 1)..];
        }

        bool endsWithNewline = content.IsEmpty || content[^1] == LineFeed;
        return new DiffTextLines(lines.ToArray(), endsWithNewline, invalid);
    }

    /// <summary>True when the first bytes hold a NUL, the same test git uses to call a file binary.</summary>
    public static bool LooksBinary(ReadOnlySpan<byte> content)
    {
        const int BinarySniffLength = 8000;
        ReadOnlySpan<byte> head = content.Length > BinarySniffLength ? content[..BinarySniffLength] : content;
        return head.Contains((byte)0);
    }
}
