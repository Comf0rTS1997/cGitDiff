using System.Globalization;
using System.Windows.Input;

namespace cGitDiff.Palette;

/// <summary>The one place a key combination becomes the text a menu, tooltip or palette row shows, and that text a key combination again.</summary>
public static class PaletteGestureText
{
    private const char Separator = '+';

    private static readonly (string Name, ModifierKeys Modifier)[] ModifierNames =
    [
        ("Ctrl", ModifierKeys.Control),
        ("Control", ModifierKeys.Control),
        ("Alt", ModifierKeys.Alt),
        ("Shift", ModifierKeys.Shift),
        ("Win", ModifierKeys.Windows),
        ("Windows", ModifierKeys.Windows),
    ];

    private static readonly IReadOnlyDictionary<string, Key> KeysByName = BuildKeysByName();

    /// <summary>Reads text such as "Ctrl+Shift+F" or "Ctrl++" in any letter case; false when it names no key.</summary>
    public static bool TryParse(string text, out Key key, out ModifierKeys modifiers)
    {
        modifiers = ModifierKeys.None;
        var rest = text.Trim();
        while (TakeModifier(ref rest, out var modifier))
        {
            modifiers |= modifier;
        }

        return KeysByName.TryGetValue(rest, out key);
    }

    public static string Format(KeyGesture gesture)
    {
        return Format(gesture.Key, gesture.Modifiers);
    }

    public static string Format(Key key, ModifierKeys modifiers)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(ModifierKeys.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(KeyName(key));
        return string.Join(Separator, parts);
    }

    // The key name is what follows the last modifier, so the plus key itself reads back from "Ctrl++".
    private static bool TakeModifier(ref string rest, out ModifierKeys modifier)
    {
        foreach (var (name, value) in ModifierNames)
        {
            if (!rest.StartsWith(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var afterName = rest[name.Length..].TrimStart();
            if (afterName.Length > 1 && afterName[0] == Separator)
            {
                rest = afterName[1..].TrimStart();
                modifier = value;
                return true;
            }
        }

        modifier = ModifierKeys.None;
        return false;
    }

    // The shown names win over the enum names, and only names count, so "1" is the digit key and not the enum value 1.
    private static Dictionary<string, Key> BuildKeysByName()
    {
        var byName = new Dictionary<string, Key>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in Enum.GetValues<Key>())
        {
            byName.TryAdd(KeyName(key), key);
        }

        foreach (var name in Enum.GetNames<Key>())
        {
            byName.TryAdd(name, Enum.Parse<Key>(name));
        }

        return byName;
    }

    private static string KeyName(Key key)
    {
        return key switch
        {
            Key.OemComma => ",",
            Key.OemPeriod => ".",
            Key.OemTilde => "`",
            Key.OemMinus => "-",
            Key.OemPlus => "+",
            Key.OemQuestion => "/",
            Key.OemSemicolon => ";",
            Key.OemQuotes => "'",
            Key.OemOpenBrackets => "[",
            Key.OemCloseBrackets => "]",
            Key.OemPipe => "\\",
            >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(CultureInfo.InvariantCulture),
            Key.Escape => "Esc",
            Key.Enter => "Enter",
            Key.Prior => "PgUp",
            Key.Next => "PgDn",
            Key.Back => "Backspace",
            Key.Delete => "Del",
            _ => key.ToString(),
        };
    }
}
