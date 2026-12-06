using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using cGitDiff.Themes;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.App;

/// <summary>The demo's design tokens: every theme declares the same keys, Light and Dark carry the demo's values, and the accent is pinned.</summary>
[Collection(WpfCollection.Name)]
public sealed partial class ThemeTokenTests : IDisposable
{
    private const string TokensUriFormat = "pack://application:,,,/cGitDiff;component/Resources/Tokens.{0}.xaml";

    private static readonly string[] DecidedKeys =
    [
        "SelBrush", "HoverBrush", "PressBrush", "AccentBrush", "AccentSoftBrush", "AccentTextBrush", "AccentHoverBrush", "OnAccentBrush",
        "StrokeBrush", "DividerBrush", "FlyoutBrush", "CardBrush", "CardSolidBrush", "LayerBrush", "LayerSolidBrush", "SmokeBrush",
        "CtrlBrush", "CtrlHoverBrush", "CtrlStroke2Brush", "T1Brush", "T2Brush", "T3Brush", "TdisBrush", "DangerFillBrush",
        "ShadowEffect", "ShadowDlgEffect", "SegOnShadowEffect", "DialogFooterBrush", "CloseHoverBrush", "StatusModifiedBrush",
        "StatusModifiedSoftBrush", "StatusRenamedBrush", "StatusRenamedSoftBrush", "TheirsBrush", "RulerModifiedBrush",
        "SplitDividerBrush", "AccentBottomStrokeColor",
    ];

    private static readonly (string Key, string Token)[] PinnedKeys =
    [
        ("ContextMenuBackground", "FlyoutBrush"), ("ContextMenuBorderBrush", "StrokeBrush"), ("ToolTipForeground", "T1Brush"),
        ("FlyoutBackground", "FlyoutBrush"), ("ContentDialogBackground", "DialogFooterBrush"), ("ContentDialogTopOverlay", "LayerSolidBrush"),
        ("ContentDialogSeparatorBorderBrush", "DividerBrush"), ("ContentDialogSmokeFill", "SmokeBrush"), ("TextControlBackground", "CtrlBrush"),
        ("TextControlFocusedBorderBrush", "AccentBrush"), ("TextControlPlaceholderForeground", "T3Brush"), ("ComboBoxDropDownBackground", "FlyoutBrush"),
        ("ScrollBarThumbFill", "T3Brush"), ("MenuBarItemBackgroundSelected", "HoverBrush"), ("MenuBarItemBackgroundPressed", "PressBrush"),
        ("PaletteRedBrush", "CloseHoverBrush"), ("TreeViewItemBackgroundPointerOver", "HoverBrush"), ("TreeViewItemBackgroundSelected", "SelBrush"),
        ("TreeViewItemSelectionIndicatorForeground", "AccentBrush"),
    ];

    private readonly WpfAppFixture wpf;

    public ThemeTokenTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task EveryTheme_DeclaresTheSameTokenKeys_AndEveryDecidedKey() => wpf.RunAsync(() =>
    {
        var light = LoadKeys("Light");
        var dark = LoadKeys("Dark");
        var highContrast = LoadKeys("HighContrast");

        Assert.Equal(light.Order(StringComparer.Ordinal), dark.Order(StringComparer.Ordinal));
        Assert.Equal(light.Order(StringComparer.Ordinal), highContrast.Order(StringComparer.Ordinal));
        Assert.All(DecidedKeys, key => Assert.Contains(key, light));
    });

    [Fact]
    public Task HighContrast_UsesSystemColorsOnly_NeverTheDemoLiterals() => wpf.RunAsync(() =>
    {
        var dictionary = Load("HighContrast");

        foreach (var key in new[] { "SelBrush", "HoverBrush", "AccentBrush", "T1Brush", "FlyoutBrush", "DividerBrush" })
        {
            var color = Assert.IsType<SolidColorBrush>(dictionary[key]).Color;

            Assert.Equal(255, color.A);
            Assert.Contains(color, SystemColorsOf());
        }
    });

    [Theory]
    [InlineData("Light", "SelBrush", "#0F000000")]
    [InlineData("Dark", "SelBrush", "#16FFFFFF")]
    [InlineData("Light", "HoverBrush", "#0A000000")]
    [InlineData("Dark", "HoverBrush", "#0FFFFFFF")]
    [InlineData("Light", "AccentSoftBrush", "#1A005FB8")]
    [InlineData("Dark", "AccentSoftBrush", "#2160CDFF")]
    [InlineData("Light", "AccentTextBrush", "#FF005FB8")]
    [InlineData("Dark", "AccentTextBrush", "#FF99EBFF")]
    [InlineData("Light", "DividerBrush", "#14000000")]
    [InlineData("Light", "SmokeBrush", "#4D000000")]
    [InlineData("Dark", "SmokeBrush", "#73000000")]
    [InlineData("Light", "FlyoutBrush", "#FFF9F9F9")]
    [InlineData("Dark", "FlyoutBrush", "#FF2C2C2C")]
    [InlineData("Dark", "CardSolidBrush", "#FF2B2B2B")]
    [InlineData("Light", "DangerFillBrush", "#FFC42B1C")]
    [InlineData("Dark", "DangerFillBrush", "#FFC42B1C")]
    [InlineData("Light", "DialogFooterBrush", "#FFF3F3F3")]
    [InlineData("Dark", "DialogFooterBrush", "#FF2B2B2B")]
    public Task Tokens_CarryTheDemoValues(string theme, string key, string expected) => wpf.RunAsync(() =>
    {
        var brush = Assert.IsType<SolidColorBrush>(Load(theme)[key]);

        Assert.Equal((Color)ColorConverter.ConvertFromString(expected), brush.Color);
    });

    [Theory]
    [InlineData("Light", 0.14, 0.19)]
    [InlineData("Dark", 0.26, 0.37)]
    public Task Shadows_HaveTheDemoOpacityPerTheme(string theme, double menuOpacity, double dialogOpacity) => wpf.RunAsync(() =>
    {
        var dictionary = Load(theme);
        var menu = Assert.IsType<DropShadowEffect>(dictionary["ShadowEffect"]);
        var dialog = Assert.IsType<DropShadowEffect>(dictionary["ShadowDlgEffect"]);

        Assert.Equal(menuOpacity, menu.Opacity, 3);
        Assert.Equal(8, menu.ShadowDepth);
        Assert.Equal(16, menu.BlurRadius);
        Assert.Equal(270, menu.Direction);
        Assert.Equal(dialogOpacity, dialog.Opacity, 3);
        Assert.Equal(32, dialog.ShadowDepth);
        Assert.Equal(64, dialog.BlurRadius);
    });

    [Theory]
    [InlineData(ThemePreference.Light)]
    [InlineData(ThemePreference.Dark)]
    public Task TheAccent_IsPinnedToTheDemo_ForTheAppAndForWpfUi(ThemePreference preference) => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(preference);
        var fill = preference == ThemePreference.Dark ? ThemeAccent.DarkFill : ThemeAccent.LightFill;
        var text = preference == ThemePreference.Dark ? ThemeAccent.DarkText : ThemeAccent.LightText;
        var wpfUiText = preference == ThemePreference.Dark ? ThemeAccent.DarkFill : ThemeAccent.LightText;
        var resources = Application.Current.Resources;

        Assert.Equal(fill, Assert.IsType<SolidColorBrush>(resources["AccentBrush"]).Color);
        Assert.Equal(fill, Assert.IsType<SolidColorBrush>(resources["AccentFillColorDefaultBrush"]).Color);
        Assert.Equal(fill, Assert.IsType<SolidColorBrush>(resources["SystemAccentColorPrimaryBrush"]).Color);
        Assert.Equal(wpfUiText, Assert.IsType<SolidColorBrush>(resources["AccentTextFillColorPrimaryBrush"]).Color);
        Assert.Equal(text, Assert.IsType<SolidColorBrush>(resources["AccentTextBrush"]).Color);
    });

    [Theory]
    [InlineData(ThemePreference.Light, "#0A000000")]
    [InlineData(ThemePreference.Dark, "#0FFFFFFF")]
    public Task ThemeService_SwapsTheTokensWithTheTheme(ThemePreference preference, string expectedHover) => wpf.RunAsync(() =>
    {
        using var app = new AppTestComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(preference);

        var hover = Assert.IsType<SolidColorBrush>(Application.Current.Resources["HoverBrush"]);

        Assert.Equal((Color)ColorConverter.ConvertFromString(expectedHover), hover.Color);
    });

    [Fact]
    public Task TheToolbarSeparator_IsTheDemoSep_OneByEighteenWithSixOfMargin() => wpf.RunAsync(() =>
    {
        var style = Assert.IsType<Style>(Application.Current.Resources["ToolbarSeparatorStyle"]);
        var separator = new System.Windows.Controls.Border { Style = style };

        Assert.Equal(1, (double)Application.Current.Resources["ToolbarSeparatorWidth"]);
        Assert.Equal(18, (double)Application.Current.Resources["ToolbarSeparatorHeight"]);
        Assert.Equal(new Thickness(6, 0, 6, 0), (Thickness)Application.Current.Resources["ToolbarSeparatorMargin"]);
        Assert.Same(Application.Current.Resources["DividerBrush"], separator.Background);
    });

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HighContrast")]
    public Task EveryKeyInTheTokenSource_ResolvesFromTheLoadedDictionary(string theme) => wpf.RunAsync(() =>
    {
        var dictionary = Load(theme);
        var declared = SourceKeys(theme);

        Assert.NotEmpty(declared);
        var missing = declared.Where(key => !dictionary.Contains(key)).ToList();

        Assert.True(missing.Count == 0, $"Declared in the source but missing at runtime: {string.Join(", ", missing)}");
    });

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HighContrast")]
    public Task PinnedWpfUiKeys_CarryTheColorOfTheirToken(string theme) => wpf.RunAsync(() =>
    {
        var dictionary = Load(theme);

        foreach (var (key, token) in PinnedKeys)
        {
            var pinned = Assert.IsType<SolidColorBrush>(dictionary[key]);
            var target = Assert.IsType<SolidColorBrush>(dictionary[token]);

            Assert.True(pinned.Color == target.Color, $"{key} should carry the color of {token} in {theme}");
        }
    });

    [Fact]
    public Task TheDefaultCodeFontName_IsTheFirstFamilyOfTheDefaultCodeFont() => wpf.RunAsync(() =>
    {
        var family = Assert.IsType<FontFamily>(Application.Current.Resources[ThemeCodeFont.FamilyKey]);

        Assert.Equal(ThemeCodeFont.DefaultFamilyName, family.Source.Split(',')[0].Trim());
    });

    [Fact]
    public void TheAccentDefaults_AreTheLightAccentTheManagerPins()
    {
        var document = System.Xml.Linq.XDocument.Load(AppSourceFiles.Find("Resources", "AccentDefaults.xaml"));
        var colors = document.Descendants(System.Xml.Linq.XName.Get("Color", "http://schemas.microsoft.com/winfx/2006/xaml/presentation"))
            .ToDictionary(color => (string)color.Attribute(System.Xml.Linq.XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))!, color => (Color)ColorConverter.ConvertFromString(color.Value));

        Assert.Equal(ThemeAccent.SelectionHighlight, colors["SystemAccentColor"]);
        Assert.Equal(ThemeAccent.LightFill, colors["SystemAccentColorPrimary"]);
        Assert.Equal(ThemeAccent.LightFill, colors["SystemAccentColorSecondary"]);
        Assert.Equal(ThemeAccent.LightHover, colors["SystemAccentColorTertiary"]);
    }

    private static HashSet<string> LoadKeys(string theme)
    {
        return Load(theme).Keys.Cast<object>().Select(key => key.ToString()!).ToHashSet(StringComparer.Ordinal);
    }

    private static List<string> SourceKeys(string theme)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "src", "cGitDiff", "Resources", $"Tokens.{theme}.xaml")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        var text = File.ReadAllText(Path.Combine(directory.FullName, "src", "cGitDiff", "Resources", $"Tokens.{theme}.xaml"));

        return KeyPattern().Matches(text).Select(match => match.Groups[1].Value).ToList();
    }

    [GeneratedRegex("x:Key=\"([^\"]+)\"")]
    private static partial Regex KeyPattern();

    private static ResourceDictionary Load(string theme)
    {
        return new ResourceDictionary { Source = new Uri(string.Format(TokensUriFormat, theme), UriKind.Absolute) };
    }

    private static IEnumerable<Color> SystemColorsOf()
    {
        return
        [
            SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.HighlightTextColor,
            SystemColors.HotTrackColor, SystemColors.MenuColor, SystemColors.ControlColor, SystemColors.ControlTextColor, SystemColors.GrayTextColor,
        ];
    }
}
