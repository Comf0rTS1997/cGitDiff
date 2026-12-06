using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using cGitDiff.Themes;

namespace cGitDiff.Tests.App;

/// <summary>A list in the Dark theme draws its item text in the theme's ink, not in the system's black.</summary>
[Collection(WpfCollection.Name)]
public sealed class ThemeListInkTests : IDisposable
{
    private readonly WpfAppFixture wpf;

    public ThemeListInkTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Theory]
    [InlineData(typeof(ListBox))]
    [InlineData(typeof(ListView))]
    [InlineData(typeof(Wpf.Ui.Controls.ListView))]
    public Task AListInTheDarkTheme_DrawsItsItemTextInTheInk(Type listType) => wpf.RunAsync(() =>
    {
        using var folder = new SettingsHolder(TempDirectory.Create("list-ink"));
        var themes = new ThemeService(folder.Store, new FakeUiDispatcher());
        themes.SetPreference(ThemePreference.Dark);
        try
        {
            var list = (ItemsControl)Activator.CreateInstance(listType)!;
            list.ItemsSource = new[] { "first row", "second row" };
            var host = new Border { Child = list };
            host.Measure(new Size(400, 300));
            host.Arrange(new Rect(0, 0, 400, 300));
            host.UpdateLayout();

            var text = FirstText(list);
            var ink = ((SolidColorBrush)Application.Current.Resources["T1Brush"]).Color;

            Assert.Equal(Color.FromRgb(0xFF, 0xFF, 0xFF), ink);
            Assert.Equal(ink, ((SolidColorBrush)text.Foreground).Color);
        }
        finally
        {
            themes.SetPreference(ThemePreference.Light);
        }
    });

    private static TextBlock FirstText(DependencyObject root)
    {
        return Descendants(root).OfType<TextBlock>().First(text => text.Text == "first row");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;

            foreach (var nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }
}
