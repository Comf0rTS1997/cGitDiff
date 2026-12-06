using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Welcome;

namespace cGitDiff.Tests.Welcome;

/// <summary>The welcome page is the demo's 640 px column, centred in the page with everything left-aligned in it.</summary>
[Collection(WpfCollection.Name)]
public sealed class WelcomeLayoutTests : IDisposable
{
    private const double PageWidth = 1280;
    private const double PageHeight = 800;

    private readonly WpfAppFixture wpf;

    public WelcomeLayoutTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task TheColumn_Is640Wide_AndSitsInTheMiddleOfThePage() => wpf.RunAsync(() =>
    {
        var page = LaidOut(withRecent: true);
        var column = Column(page);
        var centre = column.TranslatePoint(new Point(column.ActualWidth / 2, column.ActualHeight / 2), page);

        Assert.Equal(640, column.ActualWidth);
        Assert.InRange(centre.X, (PageWidth / 2) - 10, (PageWidth / 2) + 10);
        Assert.InRange(centre.Y, (PageHeight / 2) - 20, (PageHeight / 2) + 20);
    });

    [Fact]
    public Task EverythingInTheColumn_IsLeftAligned() => wpf.RunAsync(() =>
    {
        var column = Column(LaidOut(withRecent: true));
        var logo = column.Children.OfType<Wpf.Ui.Controls.ImageIcon>().Single();
        var title = column.Children.OfType<TextBlock>().First();

        Assert.Equal(HorizontalAlignment.Left, logo.HorizontalAlignment);
        Assert.Equal(TextAlignment.Left, title.TextAlignment);
        Assert.Equal("cGitDiff", title.Text);
        Assert.Equal(FontWeights.SemiBold, title.FontWeight);
        Assert.Equal(28, title.FontSize);
        Assert.Equal(new Thickness(0, 12, 0, 4), title.Margin);
    });

    [Fact]
    public Task TheTitleAndTheButtons_UseTheDemosWording_AndTheRecentRowsItsLook() => wpf.RunAsync(() =>
    {
        var column = Column(LaidOut(withRecent: true));
        var buttons = All<Wpf.Ui.Controls.Button>(column).ToList();

        Assert.Contains(column.Children.OfType<TextBlock>(), text => text.Text.Contains("Windows 11 —", StringComparison.Ordinal));
        Assert.Equal(["Open repository", "Clone…", "Init new…"], buttons.Take(3).Select(button => (string)button.Content));
        var row = buttons[3];
        Assert.Equal(new Thickness(14, 10, 14, 10), row.Padding);
        Assert.Equal(new Thickness(0, 0, 0, 4), row.Margin);
        Assert.Equal(Wpf.Ui.Controls.ControlAppearance.Transparent, row.Appearance);
        Assert.Contains(All<Border>(row), stripe => stripe.Width == 4 && stripe.Height == 28 && stripe.CornerRadius == new CornerRadius(2));
    });

    private static WelcomePage LaidOut(bool withRecent)
    {
        using var host = new ShellTestHost();
        if (withRecent)
        {
            host.Settings.Store.Update<ShellSettings>(settings => settings.WithRecent(@"C:\work\app", DateTimeOffset.Now.AddHours(-1)));
        }

        var commands = new ShellRepositoryCommands(host.Workspace, host.Windows, host.Files, host.Dialogs, null!, host.GitClient, null!, host.Toasts);
        var page = new WelcomePage { DataContext = new WelcomeViewModel(host.Settings.Store, commands, host.Windows, host.Workspace, host.Time, new WelcomeWorktreeCounter(host.GitClient)) };
        page.Measure(new Size(PageWidth, PageHeight));
        page.Arrange(new Rect(0, 0, PageWidth, PageHeight));
        page.UpdateLayout();
        return page;
    }

    private static StackPanel Column(WelcomePage page) => (StackPanel)VisualDescendants(page).First(element => element is StackPanel { MaxWidth: 640 });

    private static IEnumerable<T> All<T>(DependencyObject root)
        where T : DependencyObject
    {
        return VisualDescendants(root).OfType<T>();
    }

    private static IEnumerable<DependencyObject> VisualDescendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;

            foreach (var nested in VisualDescendants(child))
            {
                yield return nested;
            }
        }
    }
}
