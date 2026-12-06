using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Bisect;
using cGitDiff.Core.Bisect;
using cGitDiff.RichText;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using Wpf.Ui.Controls;
using static cGitDiff.Tests.Bisect.BisectTestStates;
using TextBlock = System.Windows.Controls.TextBlock;

namespace cGitDiff.Tests.Bisect;

/// <summary>Renders the strip and the start dialog through the real data templates, unshown, and fails on any binding or resource error.</summary>
[Collection(WpfCollection.Name)]
public sealed class BisectViewTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 200;

    private readonly WpfAppFixture wpf;

    public BisectViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task The_strip_shows_the_three_commits_and_the_counts_while_testing() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        ContentControl host = await RenderedAsync(new BisectStripViewModel(Testing() with { Left = 4, Right = 4 }, _ => Task.CompletedTask));

        string[] shown = VisibleTexts(host);

        Assert.Contains("Bisect", shown);
        Assert.Contains("1000000", shown);
        Assert.Contains("‹ 4", shown);
        Assert.Contains("3000000", shown);
        Assert.Contains("4 ›", shown);
        Assert.Contains("5000000", shown);
        Assert.DoesNotContain("‹ first bad commit found ›", shown);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_strip_shows_the_result_instead_of_the_counts_once_the_first_bad_commit_is_found() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        ContentControl host = await RenderedAsync(new BisectStripViewModel(Found(), _ => Task.CompletedTask));

        string[] shown = VisibleTexts(host);

        Assert.Contains("‹ first bad commit found ›", shown);
        Assert.Contains("5000000", shown);
        Assert.DoesNotContain("‹ 0", shown);
        Assert.DoesNotContain("0 ›", shown);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_test_commit_is_the_accent_button_and_the_others_are_plain() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        ContentControl host = await RenderedAsync(new BisectStripViewModel(Testing(), _ => Task.CompletedTask));

        ControlAppearance[] appearances = Descendants<Wpf.Ui.Controls.Button>(host).Select(button => button.Appearance).ToArray();

        Assert.Equal([ControlAppearance.Transparent, ControlAppearance.Primary, ControlAppearance.Transparent], appearances);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_strip_and_the_commit_under_test_draw_the_demos_bisect_glyph() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        ContentControl host = await RenderedAsync(new BisectStripViewModel(Testing(), _ => Task.CompletedTask));

        System.Windows.Shapes.Path[] paths = Descendants<System.Windows.Shapes.Path>(host).ToArray();
        Wpf.Ui.Controls.Button[] chips = Descendants<Wpf.Ui.Controls.Button>(host).ToArray();
        object geometry = Application.Current.FindResource("IconBisectGeometry");

        Assert.All(paths, path => Assert.Same(geometry, path.Data));
        Assert.True(IsShown(paths[0], host), "The leading bisect glyph is hidden.");
        Assert.Equal([false, true, false], chips.Select(chip => Descendants<System.Windows.Shapes.Path>(chip).Single()).Select(path => IsShown(path, host)));
        Assert.Equal(
            [Visibility.Visible, Visibility.Collapsed, Visibility.Visible],
            chips.Select(chip => Descendants<Wpf.Ui.Controls.SymbolIcon>(chip).Single().Visibility));
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_first_bad_chip_is_the_accent_chip_in_the_done_strip() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        ContentControl host = await RenderedAsync(new BisectStripViewModel(Found(), _ => Task.CompletedTask));

        ControlAppearance[] appearances = Descendants<Wpf.Ui.Controls.Button>(host).Select(button => button.Appearance).ToArray();

        Assert.Equal([ControlAppearance.Transparent, ControlAppearance.Primary], appearances);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_start_dialog_shows_the_explanation_both_commits_and_the_summary() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        var plan = BisectControllerHost.SamplePlan();
        ContentControl host = await RenderedAsync(new BisectStartDialogViewModel(plan));

        string[] shown = VisibleTexts(host);

        Assert.Contains(BisectText.StartIntro().ToPlain(), shown);
        Assert.Contains("start · good", shown);
        Assert.Contains("end · bad", shown);
        Assert.Contains("the good one", shown);
        Assert.Contains("the bad one", shown);
        Assert.Contains(BisectText.StartSummary(plan), shown);
        Assert.Empty(trace.Messages);
    });

    private static async Task<ContentControl> RenderedAsync(object content)
    {
        var host = new ContentControl { Content = content };
        host.Measure(new Size(LayoutWidth, LayoutHeight));
        host.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        host.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        return host;
    }

    private static string[] VisibleTexts(DependencyObject root)
    {
        return Descendants<TextBlock>(root)
            .Where(text => IsShown(text, root))
            .Select(text => RichTextInlines.GetSource(text)?.ToPlain() ?? text.Text)
            .ToArray();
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
