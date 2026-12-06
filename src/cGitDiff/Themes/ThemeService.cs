using System.Windows;
using cGitDiff.Platform;
using cGitDiff.Settings;
using cGitDiff.Shell;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace cGitDiff.Themes;

public sealed class ThemeService : IThemeService, IDisposable
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string AppsUseLightThemeValue = "AppsUseLightTheme";
    private const string DiffColorsMarker = "DiffColors.";
    private const string DiffColorsUriFormat = "pack://application:,,,/cGitDiff;component/Resources/DiffColors.{0}.xaml";
    private const string TokensMarker = "Tokens.";
    private const string TokensUriFormat = "pack://application:,,,/cGitDiff;component/Resources/Tokens.{0}.xaml";

    private readonly ISettingsStore settings;
    private readonly IPlatformUiDispatcher dispatcher;
    private bool started;

    public ThemeService(ISettingsStore settings, IPlatformUiDispatcher dispatcher)
    {
        this.settings = settings;
        this.dispatcher = dispatcher;
    }

    public event EventHandler? ThemeChanged;

    public ThemePreference Preference => settings.Get<ShellSettings>().Theme;

    public ThemeKind Current { get; private set; }

    public void Start()
    {
        if (started)
        {
            return;
        }

        started = true;
        Apply();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public void SetPreference(ThemePreference preference)
    {
        settings.Update<ShellSettings>(current => current with { Theme = preference });
        Apply();
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General)
        {
            dispatcher.Post(Apply);
        }
    }

    private void Apply()
    {
        var kind = Resolve(Preference);
        Current = kind;
        ApplicationThemeManager.Apply(ToApplicationTheme(kind), WindowBackdropType.Mica, false);
        ThemeAccent.Apply(kind);
        SwapDictionary(DiffColorsMarker, DiffColorsUriFormat, kind);
        SwapDictionary(TokensMarker, TokensUriFormat, kind);
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    private static ThemeKind Resolve(ThemePreference preference)
    {
        if (SystemParameters.HighContrast)
        {
            return ThemeKind.HighContrast;
        }

        return preference switch
        {
            ThemePreference.Light => ThemeKind.Light,
            ThemePreference.Dark => ThemeKind.Dark,
            _ => IsSystemDark() ? ThemeKind.Dark : ThemeKind.Light,
        };
    }

    private static ApplicationTheme ToApplicationTheme(ThemeKind kind) => kind switch
    {
        ThemeKind.Dark => ApplicationTheme.Dark,
        ThemeKind.HighContrast => ApplicationTheme.HighContrast,
        _ => ApplicationTheme.Light,
    };

    private static bool IsSystemDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return key?.GetValue(AppsUseLightThemeValue) is 0;
    }

    private static void SwapDictionary(string marker, string uriFormat, ThemeKind kind)
    {
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var replacement = new ResourceDictionary { Source = new Uri(string.Format(uriFormat, kind), UriKind.Absolute) };
        var index = IndexOfDictionary(dictionaries, marker);
        if (index < 0)
        {
            dictionaries.Add(replacement);
            return;
        }

        dictionaries[index] = replacement;
    }

    private static int IndexOfDictionary(IList<ResourceDictionary> dictionaries, string marker)
    {
        for (var index = 0; index < dictionaries.Count; index++)
        {
            var source = dictionaries[index].Source?.OriginalString;
            if (source is not null && source.Contains(marker, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }
}
