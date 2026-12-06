using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Lfs;
using cGitDiff.Diff;
using cGitDiff.Tests.App;
using ICSharpCode.AvalonEdit.Rendering;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the round 6 rows of the diff: UI-B-11, UI-B-54, N-04, N-06 and the whitespace control of the charter.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffRound6Tests : IDisposable
{
    private const double Width = 1000;
    private const double Height = 600;
    private const double PillHeight = 16;
    private const double Tolerance = 0.5;
    private const string ImageNote = "Binary file — rendered natively with an Image control, no text diff.";

    private readonly WpfAppFixture wpf;
    private readonly DiffViewModelHarness harness = new();

    public DiffRound6Tests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        harness.Dispose();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static async Task LayOutAsync(UIElement element)
    {
        element.Measure(new Size(Width, Height));
        element.Arrange(new Rect(0, 0, Width, Height));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        element.UpdateLayout();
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

    private async Task<DiffView> ViewAsync()
    {
        var view = new DiffView { DataContext = harness.ViewModel };
        await LayOutAsync(view);
        return view;
    }

    private static TextBlock LineCounts(DiffView view)
    {
        return Descendants<TextBlock>(view).Single(block => block.Inlines.OfType<System.Windows.Documents.Run>().Count() == 3);
    }

    [Fact]
    public Task No_syntax_token_is_bold_because_only_the_colour_tells_them_apart() => wpf.RunAsync(async () =>
    {
        var texts = new[] { "this.OnRender(context);", "public sealed class Gutter : Margin { }" };
        var model = new DiffPaneModel(texts, DiffPaneLayoutKit.ModelOf(DiffPaneLayoutKit.Code(1), DiffPaneLayoutKit.Code(2)).Rows);
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(model, Height);

        pane.SetSyntax("Sample.cs", true);
        await DiffPaneLayoutKit.LayOutAsync(pane, Height);

        IEnumerable<VisualLineElement> elements = pane.TextArea.TextView.VisualLines.SelectMany(line => line.Elements);
        Assert.NotEmpty(elements);
        Assert.DoesNotContain(elements, element => element.TextRunProperties.Typeface.Weight == FontWeights.Bold);
    });

    [Fact]
    public Task A_binary_file_says_binary_in_its_header_instead_of_the_line_counts() => wpf.RunAsync(async () =>
    {
        harness.ViewModel.Source = DiffSamples.TwoHunks() with { IsBinary = true };

        DiffView view = await ViewAsync();

        Assert.True(harness.ViewModel.IsBinaryFile);
        Assert.Equal(Visibility.Collapsed, LineCounts(view).Visibility);
        TextBlock note = Descendants<TextBlock>(view).Single(block => block.Text == "binary");
        Assert.Equal(Visibility.Visible, note.Visibility);
    });

    [Fact]
    public Task A_text_file_keeps_its_line_counts_and_hides_the_binary_word() => wpf.RunAsync(async () =>
    {
        harness.ViewModel.Source = DiffSamples.TwoHunks();

        DiffView view = await ViewAsync();

        Assert.Equal(Visibility.Visible, LineCounts(view).Visibility);
        Assert.Equal(Visibility.Collapsed, Descendants<TextBlock>(view).Single(block => block.Text == "binary").Visibility);
    });

    [Fact]
    public void The_whitespace_label_is_the_demo_one_and_the_check_follows_the_mode()
    {
        Assert.Equal("Ignore whitespace", harness.ViewModel.WhitespaceLabel);
        Assert.False(harness.ViewModel.IsWhitespaceIgnored);

        harness.ViewModel.SetWhitespaceCommand.Execute(DiffWhitespaceMode.IgnoreAll);

        Assert.True(harness.ViewModel.IsWhitespaceIgnored);
        Assert.Contains("all whitespace", harness.ViewModel.WhitespaceToolTip, StringComparison.Ordinal);
    }

    [Fact]
    public Task The_whitespace_button_shows_a_check_icon_only_while_whitespace_is_ignored() => wpf.RunAsync(async () =>
    {
        harness.ViewModel.Source = DiffSamples.TwoHunks();
        DiffView view = await ViewAsync();
        var button = (System.Windows.Controls.Button)view.FindName("WhitespaceButton");
        SymbolIcon check = Descendants<SymbolIcon>(button).Single(icon => icon.Symbol == SymbolRegular.Checkmark24);
        Assert.Equal(Visibility.Collapsed, check.Visibility);

        harness.ViewModel.SetWhitespaceCommand.Execute(DiffWhitespaceMode.IgnoreChanges);
        await LayOutAsync(view);

        Assert.Equal(Visibility.Visible, check.Visibility);
        Assert.Single(Descendants<TextBlock>(button), block => block.Text == "Ignore whitespace");
    });

    [Fact]
    public Task The_lfs_pill_of_the_header_is_16_tall_round_and_in_the_second_text_colour() => wpf.RunAsync(async () =>
    {
        harness.ViewModel.Source = DiffSamples.TwoHunks();
        harness.ViewModel.LfsMark = new LfsMark(true, null, false);
        DiffView view = await ViewAsync();
        var style = (Style)Application.Current.FindResource("DiffLfsPillStyle");

        Border pill = Descendants<Border>(view).Single(border => ReferenceEquals(border.Style, style));

        Assert.Equal(Visibility.Visible, pill.Visibility);
        Assert.Equal(PillHeight, pill.ActualHeight, Tolerance);
        Assert.Equal((CornerRadius)Application.Current.FindResource("RadiusPill"), pill.CornerRadius);
        Assert.Same(Application.Current.FindResource("SelBrush"), pill.Background);
        Assert.Equal((double)Application.Current.FindResource("FontSizeBadgeSmall"), Descendants<TextBlock>(pill).Single().FontSize);
    });

    [Fact]
    public Task The_image_note_uses_the_demo_wording_at_14_px() => wpf.RunAsync(async () =>
    {
        var panel = new DiffImagePanel { DataContext = harness.ViewModel };
        await LayOutAsync(panel);

        TextBlock note = Descendants<TextBlock>(panel).Single(block => block.Text == ImageNote);

        Assert.Equal((double)Application.Current.FindResource("FontSizeBody"), note.FontSize);
    });
}
