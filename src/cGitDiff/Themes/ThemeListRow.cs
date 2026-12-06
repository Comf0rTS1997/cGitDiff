using System.Windows;

namespace cGitDiff.Themes;

/// <summary>Switches of a list row that the implicit ListBoxItem template reads.</summary>
public static class ThemeListRow
{
    public static readonly DependencyProperty ShowsBarProperty = DependencyProperty.RegisterAttached(
        "ShowsBar",
        typeof(bool),
        typeof(ThemeListRow),
        new FrameworkPropertyMetadata(true));

    public static bool GetShowsBar(DependencyObject row)
    {
        return (bool)row.GetValue(ShowsBarProperty);
    }

    public static void SetShowsBar(DependencyObject row, bool value)
    {
        row.SetValue(ShowsBarProperty, value);
    }
}
