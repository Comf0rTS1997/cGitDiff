using System.Windows.Markup;

namespace cGitDiff.Palette;

/// <summary>A sentence in XAML that names a shortcut; the token $shortcut in the pattern is replaced by the declared shortcut.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class ShortcutSentenceExtension : MarkupExtension
{
    private const string Token = "$shortcut";

    private readonly string pattern;
    private readonly PaletteShortcut shortcut;

    public ShortcutSentenceExtension(string pattern, PaletteShortcut shortcut)
    {
        this.pattern = pattern;
        this.shortcut = shortcut;
    }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        return pattern.Replace(Token, PaletteShortcuts.Text(shortcut), StringComparison.Ordinal);
    }
}
