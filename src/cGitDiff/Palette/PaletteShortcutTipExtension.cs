using System.Windows.Markup;

namespace cGitDiff.Palette;

/// <summary>A tooltip in XAML, "Back (Alt+Left)", whose shortcut is read from the declared one.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class ShortcutTipExtension : MarkupExtension
{
    private readonly string text;
    private readonly PaletteShortcut shortcut;

    public ShortcutTipExtension(string text, PaletteShortcut shortcut)
    {
        this.text = text;
        this.shortcut = shortcut;
    }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        return PaletteShortcuts.ToolTip(text, shortcut);
    }
}
