using System.Text;

namespace cGitDiff.Core.Diff;

/// <summary>Reads the file names git writes into patch headers, including its C-style quoting.</summary>
internal static class DiffPathText
{
    private const byte Quote = (byte)'"';
    private const byte Backslash = (byte)'\\';
    private const byte Tab = (byte)'\t';
    private const int PrefixLength = 2;
    private const int OctalDigits = 3;
    private const int OctalBase = 8;
    private const string NullDevice = "/dev/null";

    /// <summary>The path of a `---` or `+++` value without its a/ or b/ prefix, or null for /dev/null.</summary>
    public static string? ParseSidePath(ReadOnlySpan<byte> value)
    {
        string text = Unquote(TrimTab(value), out _);

        if (text == NullDevice)
        {
            return null;
        }

        return text.Length > PrefixLength && text[1] == '/' ? text[PrefixLength..] : text;
    }

    /// <summary>The path of a `rename from` style value, which has no prefix.</summary>
    public static string ParsePlainPath(ReadOnlySpan<byte> value)
    {
        return Unquote(TrimTab(value), out _);
    }

    /// <summary>Splits the text after `diff --git ` into the old and new path, falling back to the old path when the two cannot be told apart.</summary>
    public static (string OldPath, string NewPath) ParseDiffGitLine(ReadOnlySpan<byte> rest)
    {
        if (!rest.IsEmpty && rest[0] == Quote)
        {
            return ParseQuotedPair(rest);
        }

        // Unquoted names that are equal on both sides make the line "a/P b/P", so P is the middle.
        int pathLength = (rest.Length - 5) / 2;

        if (pathLength > 0 && rest.Length == (pathLength * 2) + 5 && rest[(PrefixLength + pathLength)..].StartsWith(" b/"u8)
            && rest.Slice(PrefixLength, pathLength).SequenceEqual(rest.Slice(rest.Length - pathLength, pathLength)))
        {
            string path = DiffText.Decode(rest.Slice(PrefixLength, pathLength));
            return (path, path);
        }

        int split = rest.LastIndexOf(" b/"u8);
        return split < 0
            ? (ParseSidePath(rest) ?? string.Empty, string.Empty)
            : (ParseSidePath(rest[..split]) ?? string.Empty, ParseSidePath(rest[(split + 1)..]) ?? string.Empty);
    }

    private static (string OldPath, string NewPath) ParseQuotedPair(ReadOnlySpan<byte> rest)
    {
        string oldText = Unquote(rest, out int consumed);
        string oldPath = oldText.Length > PrefixLength ? oldText[PrefixLength..] : oldText;
        ReadOnlySpan<byte> tail = rest[consumed..];

        if (!tail.IsEmpty && tail[0] == (byte)' ')
        {
            tail = tail[1..];
        }

        return (oldPath, ParseSidePath(tail) ?? oldPath);
    }

    private static ReadOnlySpan<byte> TrimTab(ReadOnlySpan<byte> value)
    {
        int end = value.Length;

        while (end > 0 && value[end - 1] == Tab)
        {
            end--;
        }

        return value[..end];
    }

    private static string Unquote(ReadOnlySpan<byte> value, out int consumed)
    {
        if (value.IsEmpty || value[0] != Quote)
        {
            consumed = value.Length;
            return DiffText.Decode(value);
        }

        var bytes = new List<byte>(value.Length);
        int index = 1;

        while (index < value.Length && value[index] != Quote)
        {
            index = value[index] == Backslash ? AppendEscape(value, index + 1, bytes) : AppendByte(value[index], index, bytes);
        }

        consumed = Math.Min(index + 1, value.Length);
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static int AppendByte(byte value, int index, List<byte> bytes)
    {
        bytes.Add(value);
        return index + 1;
    }

    private static int AppendEscape(ReadOnlySpan<byte> value, int index, List<byte> bytes)
    {
        if (index >= value.Length)
        {
            return index;
        }

        byte escaped = value[index];

        if (escaped is >= (byte)'0' and <= (byte)'7')
        {
            return AppendOctal(value, index, bytes);
        }

        bytes.Add(EscapeValue(escaped));
        return index + 1;
    }

    private static int AppendOctal(ReadOnlySpan<byte> value, int index, List<byte> bytes)
    {
        int number = 0;
        int digits = 0;

        while (digits < OctalDigits && index < value.Length && value[index] is >= (byte)'0' and <= (byte)'7')
        {
            number = (number * OctalBase) + (value[index] - (byte)'0');
            index++;
            digits++;
        }

        bytes.Add((byte)number);
        return index;
    }

    private static byte EscapeValue(byte escaped)
    {
        return escaped switch
        {
            (byte)'a' => 0x07,
            (byte)'b' => 0x08,
            (byte)'f' => 0x0C,
            (byte)'n' => (byte)'\n',
            (byte)'r' => (byte)'\r',
            (byte)'t' => Tab,
            (byte)'v' => 0x0B,
            _ => escaped,
        };
    }
}
