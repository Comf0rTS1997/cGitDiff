using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Reflog;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Pickers;
using cGitDiff.Tests.Support;
using cGitDiff.Themes;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Reflog;

/// <summary>Builds the reflog window over a real view model, lays it out unshown and fails on any binding or resource error.</summary>
[Collection(WpfCollection.Name)]
public sealed class ReflogViewTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;

    private readonly WpfAppFixture wpf;

    public ReflogViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Theory]
    [InlineData(ThemePreference.Light)]
    [InlineData(ThemePreference.Dark)]
    public Task The_window_shows_a_row_per_entry_and_the_ref_picker(ThemePreference theme) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(theme);
        using var host = new ReflogTestHost();
        host.Repo.CommitFile("a.txt", "a\n", "first");
        host.Repo.CommitFile("a.txt", "b\n", "second");
        ReflogViewModel model = host.CreateViewModel();
        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;

        var window = new ReflogWindow(model, host.Dialogs, host.Toasts);
        try
        {
            window.ApplyTemplate();
            var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
            await LayOutAsync(root);

            Assert.Equal(2, Descendants<ListBoxItem>(root).Count());
            Assert.Equal(["HEAD", "main"], Descendants<ComboBox>(root).Single().Items.Cast<string>());
            Assert.Contains("Reflog", window.Title);
        }
        finally
        {
            window.Close();
        }

        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);

        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    private static async Task LayOutAsync(FrameworkElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        element.UpdateLayout();
    }

    [Fact]
    public Task The_window_wears_the_shared_header_frame_column_header_rows_and_title_bar() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var host = new ReflogTestHost();
        host.Repo.CommitFile("a.txt", "a\n", "first");
        host.Repo.CommitFile("a.txt", "b\n", "second");
        ReflogViewModel model = host.CreateViewModel();
        await model.ShowAsync(await host.OpenAsync());
        await model.PendingLoad;

        var window = new ReflogWindow(model, host.Dialogs, host.Toasts);
        try
        {
            window.ApplyTemplate();
            var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
            await LayOutAsync(root);
            var resources = Application.Current.Resources;

            var header = Descendants<Border>(root).Single(border => ReferenceEquals(border.Style, resources["PageHeaderStyle"]));
            Assert.True(header.ActualHeight >= (double)resources["PageHeaderMinHeight"]);
            Assert.Same(resources["DividerBrush"], header.BorderBrush);

            var columns = Descendants<Border>(root).Single(border => ReferenceEquals(border.Style, resources["TableHeaderStyle"]));
            Assert.Equal(LayoutRounding.Round(columns, (double)resources["TableHeaderHeight"]), columns.ActualHeight);
            Assert.Equal(["When", "Action", "Moved", "Message"], Descendants<TextBlock>(columns).Select(text => text.Text));

            var row = Descendants<ListBoxItem>(root).First();
            Assert.True(row.ActualHeight >= (double)resources["ListRowHeight"]);
            var texts = Descendants<TextBlock>(row).ToList();
            Assert.Equal((double)resources["FontSizeRow"], texts[1].FontSize);
            Assert.Equal((double)resources["FontSizeRow"], texts[3].FontSize);
            Assert.Same(resources["T2Brush"], texts[0].Foreground);
            Assert.Equal((double)resources["FontSizeCode"], texts[2].FontSize);
            Assert.Equal(((FontFamily)resources["CodeFontFamily"]).Source, texts[2].FontFamily.Source);

            var bar = Descendants<Wpf.Ui.Controls.TitleBar>(root).Single();
            Assert.False(bar.ShowMinimize);
            Assert.True(bar.ShowMaximize);
            Assert.IsType<Wpf.Ui.Controls.ImageIcon>(bar.Icon);
        }
        finally
        {
            window.Close();
        }

        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });
}
