using System.Text;
using System.Text.Unicode;

namespace cGitDiff.Core.Blame;

/// <summary>The text of the blamed file; binary files carry no text and cannot be blamed line by line.</summary>
public sealed record BlameText(string Text, int LineCount, bool IsBinary)
{
    private const int BinaryProbeLength = 8000;
    private const char LineFeed = '\n';
    private const char CarriageReturn = '\r';
    private const char CarriageReturnSymbol = '␍';
    private const char ByteOrderMark = '﻿';
    private const byte NulByte = 0;

    public static BlameText Empty => new(string.Empty, 0, false);

    /// <summary>Decodes text that needs no attribute lookup, one with a byte order mark or plain UTF-8; null when the working-tree-encoding of the path decides.</summary>
    public static BlameText? TryDecode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return Empty;
        }

        if (BlameEncodings.FromByteOrderMark(bytes) is { } marked)
        {
            return Decode(bytes, marked);
        }

        bool isPlainText = !HasNul(bytes) && Utf8.IsValid(bytes);
        return isPlainText ? Decode(bytes, Encoding.UTF8) : null;
    }

    /// <summary>Decodes with the encoding the path's working-tree-encoding names; without one, bytes with NULs are binary and anything else reads as UTF-8.</summary>
    public static BlameText FromBytes(ReadOnlySpan<byte> bytes, string? workingTreeEncoding)
    {
        if (TryDecode(bytes) is { } known)
        {
            return known;
        }

        if (BlameEncodings.Resolve(workingTreeEncoding) is { } named)
        {
            return Decode(bytes, named);
        }

        return HasNul(bytes) ? new BlameText(string.Empty, 0, true) : Decode(bytes, Encoding.UTF8);
    }

    /// <summary>Counts lines the way git blame does: each line feed ends one, and an unterminated last line counts too.</summary>
    public static int CountLines(string text)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        int lines = text.AsSpan().Count(LineFeed);
        return text[^1] == LineFeed ? lines : lines + 1;
    }

    private static bool HasNul(ReadOnlySpan<byte> bytes)
    {
        return bytes[..Math.Min(bytes.Length, BinaryProbeLength)].Contains(NulByte);
    }

    private static BlameText Decode(ReadOnlySpan<byte> bytes, Encoding encoding)
    {
        string text = ShowLoneCarriageReturns(encoding.GetString(bytes).TrimStart(ByteOrderMark));
        return new BlameText(text, CountLines(text), false);
    }

    // The editor starts a new line at a lone CR, which git does not, so every row below it would sit one line off.
    private static string ShowLoneCarriageReturns(string text)
    {
        if (!text.Contains(CarriageReturn))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);

        for (int i = 0; i < text.Length; i++)
        {
            bool isLone = text[i] == CarriageReturn && (i + 1 == text.Length || text[i + 1] != LineFeed);
            builder.Append(isLone ? CarriageReturnSymbol : text[i]);
        }

        return builder.ToString();
    }
}
