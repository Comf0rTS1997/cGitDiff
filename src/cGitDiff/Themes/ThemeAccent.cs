using System.Windows.Media;
using Wpf.Ui.Appearance;

namespace cGitDiff.Themes;

/// <summary>The demo's accent, applied to WPF-UI so its own controls match the app whatever accent Windows has.</summary>
public static class ThemeAccent
{
    public static readonly Color LightFill = Color.FromRgb(0x00, 0x5F, 0xB8);
    public static readonly Color LightText = Color.FromRgb(0x00, 0x5F, 0xB8);
    public static readonly Color LightHover = Color.FromRgb(0x1A, 0x6E, 0xBF);
    public static readonly Color DarkFill = Color.FromRgb(0x60, 0xCD, 0xFF);
    public static readonly Color DarkText = Color.FromRgb(0x99, 0xEB, 0xFF);
    public static readonly Color DarkHover = Color.FromRgb(0x5A, 0xB9, 0xE8);

    // Windows' own default blue, kept as the selection highlight color of text.
    public static readonly Color SelectionHighlight = Color.FromRgb(0x00, 0x78, 0xD4);

    /// <summary>Pins the accent for Light and Dark; high contrast keeps the system colors.</summary>
    public static void Apply(ThemeKind kind)
    {
        switch (kind)
        {
            case ThemeKind.Light:
                ApplicationAccentColorManager.Apply(SelectionHighlight, LightFill, LightText, LightHover);
                break;
            case ThemeKind.Dark:
                // WPF-UI fills Dark controls from the secondary slot, so it carries the fill; the demo's accent text stays the app's own AccentTextBrush.
                ApplicationAccentColorManager.Apply(SelectionHighlight, DarkFill, DarkFill, DarkHover);
                break;
        }
    }
}
