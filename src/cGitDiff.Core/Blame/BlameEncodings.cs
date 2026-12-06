using System.Text;

namespace cGitDiff.Core.Blame;

/// <summary>Finds the encoding of a file from its byte order mark or from the name a working-tree-encoding attribute gives.</summary>
internal static class BlameEncodings
{
    private static readonly Encoding Utf16LittleEndian = new UnicodeEncoding(false, false);
    private static readonly Encoding Utf16BigEndian = new UnicodeEncoding(true, false);
    private static readonly Encoding Utf32LittleEndian = new UTF32Encoding(false, false);
    private static readonly Encoding Utf32BigEndian = new UTF32Encoding(true, false);

    private static ReadOnlySpan<byte> Utf8Mark => [0xEF, 0xBB, 0xBF];

    private static ReadOnlySpan<byte> Utf32LittleEndianMark => [0xFF, 0xFE, 0x00, 0x00];

    private static ReadOnlySpan<byte> Utf32BigEndianMark => [0x00, 0x00, 0xFE, 0xFF];

    private static ReadOnlySpan<byte> Utf16LittleEndianMark => [0xFF, 0xFE];

    private static ReadOnlySpan<byte> Utf16BigEndianMark => [0xFE, 0xFF];

    /// <summary>The encoding a byte order mark announces, or null when the bytes start without one.</summary>
    public static Encoding? FromByteOrderMark(ReadOnlySpan<byte> bytes)
    {
        // The UTF-32 marks start like the UTF-16 ones, so they are tried first.
        if (bytes.StartsWith(Utf32LittleEndianMark))
        {
            return Utf32LittleEndian;
        }

        if (bytes.StartsWith(Utf32BigEndianMark))
        {
            return Utf32BigEndian;
        }

        if (bytes.StartsWith(Utf8Mark))
        {
            return Encoding.UTF8;
        }

        if (bytes.StartsWith(Utf16LittleEndianMark))
        {
            return Utf16LittleEndian;
        }

        return bytes.StartsWith(Utf16BigEndianMark) ? Utf16BigEndian : null;
    }

    /// <summary>The encoding a working-tree-encoding value names, or null when it is empty, unset or unknown to this machine.</summary>
    public static Encoding? Resolve(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        string key = name.Replace("-", string.Empty, StringComparison.Ordinal).Replace("_", string.Empty, StringComparison.Ordinal).ToUpperInvariant();

        return key switch
        {
            "UTF8" => Encoding.UTF8,
            "UTF16" or "UTF16LE" or "UCS2LE" => Utf16LittleEndian,
            "UTF16BE" or "UCS2BE" => Utf16BigEndian,
            "UTF32" or "UTF32LE" => Utf32LittleEndian,
            "UTF32BE" => Utf32BigEndian,
            _ => FromCodePage(name),
        };
    }

    private static Encoding? FromCodePage(string name)
    {
        try
        {
            return Encoding.GetEncoding(name);
        }
        catch (ArgumentException)
        {
            // Not built in; the code page provider knows the legacy names such as Shift_JIS.
            return System.Text.CodePagesEncodingProvider.Instance.GetEncoding(name);
        }
    }
}
