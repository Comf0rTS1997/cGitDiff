using System.Windows.Input;

namespace cGitDiff.Palette;

/// <summary>Which key combinations may open search from anywhere in a window, and Ctrl+Space when the stored one may not.</summary>
public static class PaletteSearchHotkeyRules
{
    public const Key DefaultKey = Key.Space;
    public const ModifierKeys DefaultModifiers = ModifierKeys.Control;

    private const string NoKeyText = "Hold Ctrl or Alt and press a key";
    private const string OwnJobFormat = "{0} keeps its usual job";
    private const string NeedsModifierFormat = "{0} needs Ctrl or Alt, or use an F-key";
    private const string ReservedFormat = "{0} is kept for text editing and Windows";
    private const string DeclaredFormat = "{0} is already the shortcut of another command";

    private static readonly Key[] ModifierOnlyKeys =
    [
        Key.None, Key.System, Key.ImeProcessed, Key.DeadCharProcessed,
        Key.LeftCtrl, Key.RightCtrl, Key.LeftAlt, Key.RightAlt, Key.LeftShift, Key.RightShift, Key.LWin, Key.RWin,
    ];

    private static readonly Key[] OwnJobKeys = [Key.Escape, Key.Tab, Key.Enter];

    // With Ctrl, and Shift to select, these move the caret or edit in every text box.
    private static readonly Key[] CaretKeys = [Key.Left, Key.Right, Key.Up, Key.Down, Key.Home, Key.End, Key.PageUp, Key.PageDown, Key.Back, Key.Delete, Key.Insert];

    // The search shortcut is heard before any control, so it would take these away everywhere in the window.
    private static readonly HashSet<(Key Key, ModifierKeys Modifiers)> ReservedChords =
    [
        (Key.A, ModifierKeys.Control),
        (Key.C, ModifierKeys.Control),
        (Key.V, ModifierKeys.Control),
        (Key.X, ModifierKeys.Control),
        (Key.Y, ModifierKeys.Control),
        (Key.F, ModifierKeys.Control),
        (Key.F3, ModifierKeys.None),
        (Key.F3, ModifierKeys.Shift),
        (Key.Space, ModifierKeys.Alt),
        (Key.F4, ModifierKeys.Alt),
    ];

    public static string DefaultText => PaletteGestureText.Format(DefaultKey, DefaultModifiers);

    /// <summary>True for a key that only modifies another, which starts a combination but is not one.</summary>
    public static bool IsModifierOnly(Key key)
    {
        return ModifierOnlyKeys.Contains(key);
    }

    /// <summary>Why the combination cannot open search, in words for the user, or null when it can.</summary>
    public static string? Problem(Key key, ModifierKeys modifiers)
    {
        if (IsModifierOnly(key))
        {
            return NoKeyText;
        }

        if (key == DefaultKey && modifiers == DefaultModifiers)
        {
            return null;
        }

        var text = PaletteGestureText.Format(key, modifiers);
        if (OwnJobKeys.Contains(key))
        {
            return string.Format(OwnJobFormat, PaletteGestureText.Format(key, ModifierKeys.None));
        }

        if (!modifiers.HasFlag(ModifierKeys.Control) && !modifiers.HasFlag(ModifierKeys.Alt) && !IsFunctionKey(key))
        {
            return string.Format(NeedsModifierFormat, text);
        }

        if (IsReserved(key, modifiers))
        {
            return string.Format(ReservedFormat, text);
        }

        return PaletteShortcuts.IsDeclared(key, modifiers) ? string.Format(DeclaredFormat, text) : null;
    }

    /// <summary>The gesture of the stored text; nothing stored, unreadable text or a refused combination gives Ctrl+Space.</summary>
    public static KeyGesture Resolve(string? stored)
    {
        if (stored is null || !PaletteGestureText.TryParse(stored, out var key, out var modifiers) || Problem(key, modifiers) is not null)
        {
            return new KeyGesture(DefaultKey, DefaultModifiers);
        }

        return new KeyGesture(key, modifiers);
    }

    /// <summary>The key pressed, also when Alt or an input method wraps it.</summary>
    public static Key PressedKey(KeyEventArgs e)
    {
        return e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            _ => e.Key,
        };
    }

    private static bool IsFunctionKey(Key key)
    {
        return key is >= Key.F1 and <= Key.F24;
    }

    private static bool IsReserved(Key key, ModifierKeys modifiers)
    {
        var isCaretChord = CaretKeys.Contains(key) && (modifiers == ModifierKeys.Control || modifiers == (ModifierKeys.Control | ModifierKeys.Shift));
        return isCaretChord || ReservedChords.Contains((key, modifiers));
    }
}
