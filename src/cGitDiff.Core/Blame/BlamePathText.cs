using System.Text;

namespace cGitDiff.Core.Blame;

/// <summary>Reads a path from blame output, undoing the C-style quoting git adds around names with quotes, backslashes or control characters.</summary>
internal static class BlamePathText
{
    private const byte Quote = (byte)'"';
    private const byte Backslash = (byte)'\\';
    private const int OctalDigits = 3;
    private const int OctalBase = 8;
    private const byte ZeroDigit = (byte)'0';
    private const byte LastOctalDigit = ZeroDigit + OctalBase - 1;
    private const byte BellByte = 0x07;
    private const byte BackspaceByte = 0x08;
    private const byte FormFeedByte = 0x0C;
    private const byte VerticalTabByte = 0x0B;

    public static string Decode(ReadOnlySpan<byte> text)
    {
        if (text.Length < 2 || text[0] != Quote || text[^1] != Quote)
        {
            return Encoding.UTF8.GetString(text);
        }

        ReadOnlySpan<byte> inner = text[1..^1];
        var bytes = new List<byte>(inner.Length);

        for (int i = 0; i < inner.Length; i++)
        {
            bytes.Add(inner[i] == Backslash && i + 1 < inner.Length ? ReadEscape(inner, ref i) : inner[i]);
        }

        return Encoding.UTF8.GetString([.. bytes]);
    }

    private static byte ReadEscape(ReadOnlySpan<byte> inner, ref int index)
    {
        byte code = inner[++index];

        if (IsOctal(code))
        {
            return ReadOctal(inner, ref index, code);
        }

        return code switch
        {
            (byte)'n' => (byte)'\n',
            (byte)'t' => (byte)'\t',
            (byte)'r' => (byte)'\r',
            (byte)'a' => BellByte,
            (byte)'b' => BackspaceByte,
            (byte)'f' => FormFeedByte,
            (byte)'v' => VerticalTabByte,
            _ => code,
        };
    }

    private static byte ReadOctal(ReadOnlySpan<byte> inner, ref int index, byte first)
    {
        int value = first - ZeroDigit;
        int digits = 1;

        while (digits < OctalDigits && index + 1 < inner.Length && IsOctal(inner[index + 1]))
        {
            value = (value * OctalBase) + (inner[++index] - ZeroDigit);
            digits++;
        }

        return (byte)value;
    }

    private static bool IsOctal(byte code)
    {
        return code >= ZeroDigit && code <= LastOctalDigit;
    }
}
