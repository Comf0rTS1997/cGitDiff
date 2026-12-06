using System.Text;

namespace cGitDiff.Diff;

/// <summary>Splits the content of a file into display lines, for the lines an Expand click reveals.</summary>
public static class DiffContentLines
{
    private const char LineFeed = '\n';
    private const char CarriageReturn = '\r';
    private const int BomLength = 2;
    private const byte LittleEndianFirst = 0xFF;
    private const byte LittleEndianSecond = 0xFE;
    private const int SniffLength = 200;
    private const int MinSniffLength = 4;

    /// <summary>Text as the file stores it: UTF-16 when it starts with a byte order mark or shows the zero bytes of Latin text in that encoding, otherwise UTF-8.</summary>
    private static string Decode(byte[] content)
    {
        if (content.Length >= BomLength && content[0] == LittleEndianFirst && content[1] == LittleEndianSecond)
        {
            return Encoding.Unicode.GetString(content, BomLength, content.Length - BomLength);
        }

        if (content.Length >= BomLength && content[0] == LittleEndianSecond && content[1] == LittleEndianFirst)
        {
            return Encoding.BigEndianUnicode.GetString(content, BomLength, content.Length - BomLength);
        }

        return LooksLikeUtf16(content, 1) ? Encoding.Unicode.GetString(content) : LooksLikeUtf16(content, 0) ? Encoding.BigEndianUnicode.GetString(content) : Encoding.UTF8.GetString(content);
    }

    // Latin text in UTF-16 has a zero byte in every second position and none in the others.
    private static bool LooksLikeUtf16(byte[] content, int zeroParity)
    {
        int sample = Math.Min(content.Length, SniffLength) / BomLength * BomLength;

        if (sample < MinSniffLength)
        {
            return false;
        }

        for (int i = 0; i < sample; i++)
        {
            bool expectsZero = i % BomLength == zeroParity;

            if (expectsZero && content[i] != 0 || !expectsZero && content[i] == 0)
            {
                return false;
            }
        }

        return true;
    }

    public static string[] Split(byte[] content)
    {
        string text = Decode(content);

        if (text.Length == 0)
        {
            return [];
        }

        string[] lines = text.Split(LineFeed);
        int count = text[^1] == LineFeed ? lines.Length - 1 : lines.Length;
        var result = new string[count];

        for (int i = 0; i < count; i++)
        {
            result[i] = DiffRowText.Safe(lines[i].EndsWith(CarriageReturn) ? lines[i][..^1] : lines[i]);
        }

        return result;
    }
}
