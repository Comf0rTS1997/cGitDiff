using System.Text;

namespace cGitDiff.Converters;

/// <summary>The demo's avatar rules: initials from the words of a name, and a palette index from a hash of the name.</summary>
public static class ConverterAvatarName
{
    public const int PaletteSize = 6;

    private const int MaxInitials = 2;
    private const uint HashFactor = 31;

    private static readonly char[] WordSeparators = [' ', '\t', '\r', '\n', '.'];

    /// <summary>The first character of each word, at most two, in upper case; empty for an empty name.</summary>
    public static string Initials(string name)
    {
        var initials = new StringBuilder();
        foreach (var word in name.Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (initials.Length >= MaxInitials)
            {
                break;
            }

            initials.Append(char.ToUpperInvariant(word[0]));
        }

        return initials.ToString();
    }

    /// <summary>The slot of the avatar palette for a name; the same name always gets the same slot.</summary>
    public static int PaletteIndex(string name)
    {
        uint hash = 0;
        foreach (var rune in name.EnumerateRunes())
        {
            hash = unchecked((hash * HashFactor) + FirstUnit(rune));
        }

        return (int)(hash % PaletteSize);
    }

    // The demo hashes charCodeAt(0) of each code point, which is its first UTF-16 unit.
    private static uint FirstUnit(Rune rune)
    {
        Span<char> units = stackalloc char[2];
        rune.EncodeToUtf16(units);
        return units[0];
    }
}
