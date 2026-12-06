using System.Windows;
using System.Windows.Media;
using cGitDiff.Diff;
using cGitDiff.Platform;
using cGitDiff.Settings;

namespace cGitDiff.Themes;

/// <summary>Puts the code font and size of the Settings window into the CodeFontFamily and FontSizeCode resources, so every code surface follows them.</summary>
public sealed class ThemeCodeFont : IDisposable
{
    public const string FamilyKey = "CodeFontFamily";
    public const string SizeKey = "FontSizeCode";

    /// <summary>The first family of the default code font in Layout.xaml, which the Settings box shows while no font is chosen.</summary>
    public const string DefaultFamilyName = "Cascadia Mono";

    private readonly ISettingsStore settings;
    private readonly IPlatformUiDispatcher dispatcher;
    private FontFamily? defaultFamily;
    private double defaultSize;
    private bool started;

    public ThemeCodeFont(ISettingsStore settings, IPlatformUiDispatcher dispatcher)
    {
        this.settings = settings;
        this.dispatcher = dispatcher;
    }

    public void Start()
    {
        if (started)
        {
            return;
        }

        started = true;
        var resources = Application.Current.Resources;
        defaultFamily = (FontFamily)resources[FamilyKey];
        defaultSize = (double)resources[SizeKey];
        settings.Changed += OnSettingsChanged;
        Apply();
    }

    public void Dispose()
    {
        settings.Changed -= OnSettingsChanged;
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Affects<DiffSettings>())
        {
            dispatcher.Post(Apply);
        }
    }

    private void Apply()
    {
        var diff = settings.Get<DiffSettings>();
        var resources = Application.Current.Resources;
        resources[FamilyKey] = string.IsNullOrWhiteSpace(diff.CodeFontFamily) ? defaultFamily : new FontFamily(diff.CodeFontFamily);
        resources[SizeKey] = diff.CodeFontSize > 0 ? diff.CodeFontSize : defaultSize;
    }
}
