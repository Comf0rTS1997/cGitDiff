using System.Text;

namespace cGitDiff.Core.Staging;

/// <summary>Reads the paths out of `git clean -n` output, undoing git's C-style quoting of unusual names.</summary>
public static class StagingCleanOutput
{
    private const string WouldRemovePrefix = "Would remove ";
    private const byte LineFeed = (byte)'\n';
    private const byte CarriageReturn = (byte)'\r';
    private const byte Quote = (byte)'"';
    private const byte Backslash = (byte)'\\';
    private const byte Bell = 0x07;
    private const byte Backspace = 0x08;
    private const byte Tab = 0x09;
    private const byte VerticalTab = 0x0B;
    private const byte FormFeed = 0x0C;
    private const int OctalDigits = 3;
    private const int OctalBase = 8;

    private static readonly UTF8Encoding Utf8 = new(false);

    public static IReadOnlyList<string> Parse(ReadOnlySpan<byte> stdout)
    {
        var paths = new List<string>();
        ReadOnlySpan<byte> prefix = Utf8.GetBytes(WouldRemovePrefix);
        ReadOnlySpan<byte> rest = stdout;

        while (!rest.IsEmpty)
        {
            int end = rest.IndexOf(LineFeed);
            ReadOnlySpan<byte> line = end < 0 ? rest : rest[..end];
            rest = end < 0 ? default : rest[(end + 1)..];

            if (line.StartsWith(prefix))
            {
                paths.Add(Unquote(TrimLineEnd(line[prefix.Length..])));
            }
        }

        return paths;
    }

    private static ReadOnlySpan<byte> TrimLineEnd(ReadOnlySpan<byte> line)
    {
        return !line.IsEmpty && line[^1] == CarriageReturn ? line[..^1] : line;
    }

    private static string Unquote(ReadOnlySpan<byte> text)
    {
        if (text.Length < 2 || text[0] != Quote || text[^1] != Quote)
        {
            return Utf8.GetString(text);
        }

        ReadOnlySpan<byte> inner = text[1..^1];
        var bytes = new List<byte>(inner.Length);

        for (int i = 0; i < inner.Length; i++)
        {
            if (inner[i] != Backslash || i + 1 >= inner.Length)
            {
                bytes.Add(inner[i]);
                continue;
            }

            i = AppendEscape(inner, i + 1, bytes);
        }

        return Utf8.GetString([.. bytes]);
    }

    private static int AppendEscape(ReadOnlySpan<byte> inner, int index, List<byte> bytes)
    {
        byte letter = inner[index];

        if (letter is >= (byte)'0' and <= (byte)'7')
        {
            int value = 0;
            int consumed = 0;

            while (consumed < OctalDigits && index + consumed < inner.Length && inner[index + consumed] is >= (byte)'0' and <= (byte)'7')
            {
                value = (value * OctalBase) + (inner[index + consumed] - (byte)'0');
                consumed++;
            }

            bytes.Add((byte)value);
            return index + consumed - 1;
        }

        bytes.Add(letter switch
        {
            (byte)'a' => Bell,
            (byte)'b' => Backspace,
            (byte)'f' => FormFeed,
            (byte)'n' => LineFeed,
            (byte)'r' => CarriageReturn,
            (byte)'t' => Tab,
            (byte)'v' => VerticalTab,
            _ => letter,
        });
        return index;
    }
}
