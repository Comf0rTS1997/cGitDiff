using System.Windows;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace cGitDiff.Rebase;

/// <summary>The small window an editor mode shows when no running app is waiting for its file, so the file can still be edited.</summary>
public static class RebaseEditorFallback
{
    private const string LayoutUri = "pack://application:,,,/cGitDiff;component/Resources/Layout.xaml";
    private const string StylesUri = "pack://application:,,,/cGitDiff;component/Resources/Styles.xaml";

    /// <summary>Returns the edited text, or null when the user cancelled.</summary>
    public static string? Show(string title, string content)
    {
        EnsureApplication();
        var window = new RebaseEditorFallbackWindow();
        window.Configure(title, content);
        return window.ShowDialog() == true ? window.EditedText : null;
    }

    // This process starts before the app, so it has no application object and so no theme and no layout resources.
    private static void EnsureApplication()
    {
        if (Application.Current is not null)
        {
            return;
        }

        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Resources.MergedDictionaries.Add(new ThemesDictionary { Theme = ApplicationTheme.Light });
        application.Resources.MergedDictionaries.Add(new ControlsDictionary());
        application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(LayoutUri, UriKind.Absolute) });
        application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(StylesUri, UriKind.Absolute) });
        ApplicationThemeManager.ApplySystemTheme();
    }
}
