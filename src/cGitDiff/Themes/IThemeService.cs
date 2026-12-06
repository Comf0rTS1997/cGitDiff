namespace cGitDiff.Themes;

/// <summary>Applies the WPF-UI theme and the matching diff color dictionary, and follows Windows when set to System.</summary>
public interface IThemeService
{
    event EventHandler? ThemeChanged;

    ThemePreference Preference { get; }

    ThemeKind Current { get; }

    /// <summary>Applies the saved preference and starts following Windows; call once on the UI thread at startup.</summary>
    void Start();

    /// <summary>Saves the preference and applies it.</summary>
    void SetPreference(ThemePreference preference);
}
