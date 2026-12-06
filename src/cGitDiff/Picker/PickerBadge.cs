using Wpf.Ui.Controls;

namespace cGitDiff.Picker;

/// <summary>A small icon-and-text marker at the right end of a picker row.</summary>
public sealed record PickerBadge(SymbolRegular? Icon, string Text, bool IsWarning)
{
    public const string Separator = " · ";

    /// <summary>True when the badge continues the one before it, so the row draws a separator and no gap.</summary>
    public bool IsJoined { get; init; }

    public bool HasIcon => Icon is not null;

    public bool HasText => Text.Length > 0;

    public SymbolRegular IconSymbol => Icon ?? default;

    public static PickerBadge OfText(string text)
    {
        return new PickerBadge(null, text, false);
    }

    public static PickerBadge OfIcon(SymbolRegular icon, string text)
    {
        return new PickerBadge(icon, text, false);
    }

    public static PickerBadge Warning(string text)
    {
        return new PickerBadge(null, text, true);
    }

    public static PickerBadge JoinedText(string text)
    {
        return new PickerBadge(null, text, false) { IsJoined = true };
    }

    public static PickerBadge JoinedWarning(string text)
    {
        return new PickerBadge(null, text, true) { IsJoined = true };
    }
}
