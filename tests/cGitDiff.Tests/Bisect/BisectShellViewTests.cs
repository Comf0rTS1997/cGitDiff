using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.Bisect;
using cGitDiff.RichText;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using Microsoft.Extensions.DependencyInjection;
using static cGitDiff.Tests.Bisect.BisectTestStates;
using TextBlock = System.Windows.Controls.TextBlock;

namespace cGitDiff.Tests.Bisect;

/// <summary>Builds the real shell window, puts its session in a bisect and looks for the buttons the user needs in the tree it lays out, unshown.</summary>
[Collection(WpfCollection.Name)]
public sealed class BisectShellViewTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;

    private readonly WpfAppFixture wpf;

    public BisectShellViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task The_state_bar_of_the_shell_window_has_visible_enabled_Good_Bad_Skip_and_End_buttons_while_testing() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var window = scope.ServiceProvider.GetRequiredService<ShellWindow>();

        try
        {
            FrameworkElement root = TemplateRoot(window);
            await LayOutAsync(root);
            Assert.Empty(ButtonsLabelled(root));

            scope.ServiceProvider.GetRequiredService<BisectSession>().Apply(Testing());
            await LayOutAsync(root);

            Dictionary<string, Wpf.Ui.Controls.Button> buttons = ButtonsLabelled(root);
            Assert.Equal(["Good", "Bad", "Skip", "End bisect"], buttons.Keys.ToArray());
            Assert.All(buttons.Values, button =>
            {
                string name = ((ShellStateBarAction)button.DataContext).Label;
                Assert.True(IsShown(button, root), $"{name} is hidden.");
                Assert.True(button.IsEnabled, $"{name} is disabled.");
                Assert.True(button.ActualWidth > 0 && button.ActualHeight > 0, $"{name} has no size.");
            });
            Assert.Contains(Descendants<TextBlock>(root), text => RichTextInlines.GetSource(text)?.ToPlain().StartsWith("Bisect mode", StringComparison.Ordinal) == true);
        }
        finally
        {
            window.Close();
        }

        Assert.Empty(trace.Messages);
    });

    private static Dictionary<string, Wpf.Ui.Controls.Button> ButtonsLabelled(DependencyObject root)
    {
        string[] wanted = ["Good", "Bad", "Skip", "End bisect"];
        return Descendants<Wpf.Ui.Controls.Button>(root)
            .Where(button => button.DataContext is ShellStateBarAction action && wanted.Contains(action.Label))
            .ToDictionary(button => ((ShellStateBarAction)button.DataContext).Label);
    }

    private static FrameworkElement TemplateRoot(Window window)
    {
        Assert.True(window.ApplyTemplate() || VisualTreeHelper.GetChildrenCount(window) > 0, $"{window.GetType().Name} has no template.");
        return Assert.IsAssignableFrom<FrameworkElement>(VisualTreeHelper.GetChild(window, 0));
    }

    private static async Task LayOutAsync(UIElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
    }

    private static bool IsShown(DependencyObject element, DependencyObject root)
    {
        for (DependencyObject? current = element; current is not null && current != root; current = VisualTreeHelper.GetParent(current))
        {
            if (current is UIElement shown && shown.Visibility != Visibility.Visible)
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);

        for (int index = 0; index < count; index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);

            if (child is T match)
            {
                yield return match;
            }

            foreach (T inner in Descendants<T>(child))
            {
                yield return inner;
            }
        }
    }
}
