using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Diff;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the diff header row: its badge, path, counts and controls sit on one centre line and its text on one baseline.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffHeaderAlignmentTests : IDisposable
{
    private const double Width = 1000;
    private const double Height = 200;
    private const double Tolerance = 0.5;
    private const string LineHeightKey = "DiffHeaderLineHeight";

    private readonly WpfAppFixture wpf;
    private readonly DiffViewModelHarness harness = new();

    public DiffHeaderAlignmentTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        harness.Dispose();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);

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

    private static Rect RectIn(FrameworkElement element, FrameworkElement header)
    {
        return element.TransformToAncestor(header).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
    }

    private static double CentreOf(Rect rect)
    {
        return rect.Top + (rect.Height / 2);
    }

    // A text that sits under a collapsed control is not laid out, so only what shows counts.
    private static bool IsShown(FrameworkElement element, FrameworkElement header)
    {
        for (DependencyObject? current = element; current is not null && !ReferenceEquals(current, header); current = VisualTreeHelper.GetParent(current))
        {
            if (current is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    // Loaded through the view model, so the controls that need a place to reload from show too.
    private async Task<Border> LaidOutHeaderAsync()
    {
        await harness.LoadAsync(harness.Unstaged);
        var view = new DiffView { DataContext = harness.ViewModel };
        view.Measure(new Size(Width, Height));
        view.Arrange(new Rect(0, 0, Width, Height));
        view.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        view.UpdateLayout();
        return (Border)((Grid)view.Content).Children[0];
    }

    // The items of the row: the controls of the header panel, each without its slot, and what the path panel holds.
    private static List<FrameworkElement> RowItems(Border header)
    {
        var row = Descendants<DiffHeaderPanel>(header).Single();
        var path = Descendants<DiffHeaderPathPanel>(header).Single();
        IEnumerable<FrameworkElement> controls = row.Children.Cast<FrameworkElement>().Select(child => child is Border { Child: FrameworkElement inner } ? inner : child);
        return controls.Concat(path.Children.Cast<FrameworkElement>()).Append(row).Where(item => IsShown(item, header)).ToList();
    }

    [Fact]
    public Task Every_item_of_the_header_row_is_centred_on_the_row() => wpf.RunAsync(async () =>
    {
        Border header = await LaidOutHeaderAsync();
        double rowCentre = header.Padding.Top + ((header.ActualHeight - header.BorderThickness.Bottom - header.Padding.Top - header.Padding.Bottom) / 2);
        List<FrameworkElement> items = RowItems(header);

        Assert.True(items.Count >= 8, "The row holds fewer items than the test expects, so it shows nothing.");
        Assert.All(items, item => Assert.True(Math.Abs(CentreOf(RectIn(item, header)) - rowCentre) <= Tolerance, $"{item.GetType().Name} is centred at {CentreOf(RectIn(item, header))}, the row at {rowCentre}."));
    });

    [Fact]
    public Task The_text_of_the_header_row_shares_one_baseline_whatever_its_font_and_size() => wpf.RunAsync(async () =>
    {
        Border header = await LaidOutHeaderAsync();
        var lineHeight = (double)Application.Current.FindResource(LineHeightKey);
        List<TextBlock> texts = Descendants<TextBlock>(header)
            .Where(text => IsShown(text, header) && text.Text.Length > 0 && text.LineHeight == lineHeight)
            .ToList();
        double[] baselines = texts.Select(text => RectIn(text, header).Top + text.BaselineOffset).ToArray();

        Assert.True(texts.Count >= 7, "The row holds fewer lines of text than the test expects, so it shows nothing.");
        Assert.Contains(texts, text => text.FontFamily.Source.StartsWith("Cascadia", StringComparison.Ordinal));
        Assert.Contains(texts, text => text.FontSize > 13);
        Assert.InRange(baselines.Max() - baselines.Min(), 0, Tolerance);
    });

    [Fact]
    public Task The_counts_sit_on_the_baseline_of_the_file_name() => wpf.RunAsync(async () =>
    {
        Border header = await LaidOutHeaderAsync();
        List<TextBlock> texts = Descendants<TextBlock>(header).Where(text => IsShown(text, header)).ToList();
        TextBlock name = texts.Single(text => text.Text == "f");
        TextBlock counts = texts.Single(text => text.Text.StartsWith('+'));

        Assert.Equal(RectIn(name, header).Top + name.BaselineOffset, RectIn(counts, header).Top + counts.BaselineOffset, Tolerance);
    });
}
