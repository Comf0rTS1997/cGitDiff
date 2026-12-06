using System.Numerics;

namespace cGitDiff.Core.Git;

/// <summary>A git object id (SHA-1 or SHA-256) stored inline as four words, cheap to keep by the hundred thousand.</summary>
public readonly struct GitObjectId : IEquatable<GitObjectId>, IComparable<GitObjectId>
{
    public const int Sha1ByteLength = 20;
    public const int Sha256ByteLength = 32;
    public const int Sha1HexLength = Sha1ByteLength * 2;
    public const int Sha256HexLength = Sha256ByteLength * 2;

    private const int BytesPerWord = 8;
    private const int BitsPerByte = 8;
    private const int BitsPerNibble = 4;
    private const int WordCount = 4;
    private const int DecimalDigitCount = 10;
    private const int HexLetterCount = 6;
    private const uint AsciiCaseBit = 0x20;
    private const uint MaxAscii = 0x7F;
    private const int InvalidNibble = -1;
    private const int LowNibbleMask = 0xF;
    private const string HexDigits = "0123456789abcdef";

    private readonly ulong word0;
    private readonly ulong word1;
    private readonly ulong word2;
    private readonly ulong word3;
    private readonly byte byteLength;

    private GitObjectId(ulong word0, ulong word1, ulong word2, ulong word3, int byteLength)
    {
        this.word0 = word0;
        this.word1 = word1;
        this.word2 = word2;
        this.word3 = word3;
        this.byteLength = (byte)byteLength;
    }

    public static GitObjectId Empty => default;

    public bool IsEmpty => byteLength == 0;

    public int ByteLength => byteLength;

    public int HexLength => byteLength * 2;

    public bool IsZero => !IsEmpty && (word0 | word1 | word2 | word3) == 0;

    public static GitObjectId FromBytes(ReadOnlySpan<byte> raw)
    {
        if (raw.Length != Sha1ByteLength && raw.Length != Sha256ByteLength)
        {
            throw new ArgumentException($"An object id has {Sha1ByteLength} or {Sha256ByteLength} bytes, not {raw.Length}.", nameof(raw));
        }

        Span<ulong> words = stackalloc ulong[WordCount];

        for (int i = 0; i < raw.Length; i++)
        {
            words[i / BytesPerWord] |= (ulong)raw[i] << ShiftOf(i);
        }

        return new GitObjectId(words[0], words[1], words[2], words[3], raw.Length);
    }

    public static bool TryParse(ReadOnlySpan<byte> hex, out GitObjectId id)
    {
        return TryParseCore(hex, out id);
    }

    public static bool TryParse(ReadOnlySpan<char> hex, out GitObjectId id)
    {
        return TryParseCore(hex, out id);
    }

    public static GitObjectId Parse(ReadOnlySpan<byte> hex)
    {
        if (!TryParseCore(hex, out GitObjectId id))
        {
            throw new FormatException("Not a valid git object id.");
        }

        return id;
    }

    public static GitObjectId Parse(ReadOnlySpan<char> hex)
    {
        if (!TryParseCore(hex, out GitObjectId id))
        {
            throw new FormatException($"Not a valid git object id: '{hex}'.");
        }

        return id;
    }

    public void CopyTo(Span<byte> destination)
    {
        for (int i = 0; i < byteLength; i++)
        {
            destination[i] = ByteAt(i);
        }
    }

    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        int length = HexLength;

        if (destination.Length < length)
        {
            charsWritten = 0;
            return false;
        }

        for (int i = 0; i < byteLength; i++)
        {
            byte value = ByteAt(i);
            destination[i * 2] = HexDigits[value >> BitsPerNibble];
            destination[(i * 2) + 1] = HexDigits[value & LowNibbleMask];
        }

        charsWritten = length;
        return true;
    }

    public override string ToString()
    {
        return string.Create(HexLength, this, static (span, id) => id.TryFormat(span, out _));
    }

    public string ToShortString(int length)
    {
        int clamped = Math.Clamp(length, 0, HexLength);
        return string.Create(clamped, this, static (span, id) =>
        {
            Span<char> full = stackalloc char[Sha256HexLength];
            id.TryFormat(full, out _);
            full[..span.Length].CopyTo(span);
        });
    }

    public bool Equals(GitObjectId other)
    {
        return word0 == other.word0 && word1 == other.word1 && word2 == other.word2 && word3 == other.word3 && byteLength == other.byteLength;
    }

    public override bool Equals(object? obj)
    {
        return obj is GitObjectId other && Equals(other);
    }

    public override int GetHashCode()
    {
        return word0.GetHashCode();
    }

    public int CompareTo(GitObjectId other)
    {
        int result = word0.CompareTo(other.word0);

        if (result != 0)
        {
            return result;
        }

        result = word1.CompareTo(other.word1);

        if (result != 0)
        {
            return result;
        }

        result = word2.CompareTo(other.word2);

        if (result != 0)
        {
            return result;
        }

        result = word3.CompareTo(other.word3);
        return result != 0 ? result : byteLength.CompareTo(other.byteLength);
    }

    public static bool operator ==(GitObjectId left, GitObjectId right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(GitObjectId left, GitObjectId right)
    {
        return !left.Equals(right);
    }

    private static int ShiftOf(int byteIndex)
    {
        return (BytesPerWord - 1 - (byteIndex % BytesPerWord)) * BitsPerByte;
    }

    private static bool TryParseCore<TChar>(ReadOnlySpan<TChar> hex, out GitObjectId id)
        where TChar : unmanaged, IBinaryInteger<TChar>
    {
        id = default;

        if (hex.Length != Sha1HexLength && hex.Length != Sha256HexLength)
        {
            return false;
        }

        int length = hex.Length / 2;
        Span<ulong> words = stackalloc ulong[WordCount];

        for (int i = 0; i < length; i++)
        {
            int high = NibbleOf(uint.CreateTruncating(hex[i * 2]));
            int low = NibbleOf(uint.CreateTruncating(hex[(i * 2) + 1]));

            if ((high | low) < 0)
            {
                return false;
            }

            words[i / BytesPerWord] |= (ulong)((high << BitsPerNibble) | low) << ShiftOf(i);
        }

        id = new GitObjectId(words[0], words[1], words[2], words[3], length);
        return true;
    }

    private static int NibbleOf(uint c)
    {
        if (c > MaxAscii)
        {
            return InvalidNibble;
        }

        if (c - '0' < DecimalDigitCount)
        {
            return (int)(c - '0');
        }

        uint lower = c | AsciiCaseBit;
        return lower - 'a' < HexLetterCount ? (int)(lower - 'a') + DecimalDigitCount : InvalidNibble;
    }

    private byte ByteAt(int index)
    {
        ulong word = (index / BytesPerWord) switch
        {
            0 => word0,
            1 => word1,
            2 => word2,
            _ => word3,
        };

        return (byte)(word >> ShiftOf(index));
    }
}
