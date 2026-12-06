using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Diff;
using cGitDiff.Menus;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Diff;

/// <summary>Tests for the diff header as it narrows: the labels turn into icons, the less important controls fold into the More menu, and the More button and the whole-file toggle stay reachable.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffHeaderOverflowTests : IDisposable
{
    private const double Height = 300;
    private const double Tolerance = 0.5;
    private const double WidestWidth = 1000;
    private const double NarrowestWidth = 280;
    private const double WidthStep = 10;
    private const string LongPath = "src/Some.Long.Project.Name/Features/Deeply/Nested/Folder/StructureOfTheRepository/TheFileName.cs";
    private const string LongName = "BlameGutterMarginWithAVeryLongNameThatCannotFitTheHeader";
    private const string LongNamePath = "src/Some/Deeply/Nested/Folder/" + LongName + ".cs";
    private const string ContextInactiveReason = "Context applies when unchanged regions are collapsed";

    private static readonly string[] FoldOrder =
    [
        DiffHeaderFold.Context,
        DiffHeaderFold.Whitespace,
        DiffHeaderFold.Changes,
        DiffHeaderFold.Mode,
        DiffHeaderFold.WholeFile,
    ];

    private readonly WpfAppFixture wpf;
    private readonly DiffViewModelHarness harness = new();

    public DiffHeaderOverflowTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        harness.Dispose();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private DiffViewModel Vm => harness.ViewModel;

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

    private static Rect RectIn(FrameworkElement element, FrameworkElement root)
    {
        return element.TransformToAncestor(root).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
    }

    private static DiffHeaderPanel HeaderOf(DiffView view)
    {
        return (DiffHeaderPanel)view.FindName("HeaderPanel");
    }

    private async Task<DiffView> OpenAsync(double width, string path, bool isWholeFile)
    {
        harness.Diffs.Response = DiffSamples.TwoHunks() with { Path = path };
        await harness.LoadShowingAsync(harness.Unstaged, isWholeFile);
        var view = new DiffView { DataContext = Vm };
        await LayOutAsync(view, width);
        return view;
    }

    private static async Task LayOutAsync(DiffView view, double width)
    {
        view.Measure(new Size(width, Height));
        view.Arrange(new Rect(0, 0, width, Height));
        view.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        view.UpdateLayout();
    }

    // Every control that shows, as the rectangle it takes in the view.
    private static List<(UIElement Slot, Rect Rect)> ShownControls(DiffView view, DiffHeaderPanel panel)
    {
        return panel.Children.Cast<UIElement>()
            .Where(child => child is not DiffHeaderPathPanel && child.Visibility == Visibility.Visible)
            .Select(child => (child, RectIn((FrameworkElement)child, view)))
            .Where(shown => shown.Item2.Width > 0)
            .ToList();
    }

    [Theory]
    [InlineData(360)]
    [InlineData(500)]
    [InlineData(800)]
    public Task The_more_button_and_the_whole_file_toggle_are_reachable_and_nothing_is_clipped(double width) => wpf.RunAsync(async () =>
    {
        DiffView view = await OpenAsync(width, LongPath, false);
        DiffHeaderPanel panel = HeaderOf(view);
        Rect panelRect = RectIn(panel, view);
        Rect pathRect = RectIn(Descendants<DiffHeaderPathPanel>(view).Single(), view);
        List<(UIElement Slot, Rect Rect)> shown = ShownControls(view, panel);
        var more = (FrameworkElement)view.FindName("MoreButton");

        Assert.Contains(shown, control => ReferenceEquals(control.Slot, more));
        Assert.InRange(panelRect.Right, 0, width + Tolerance);
        Assert.All(shown, control => Assert.True(control.Rect.Left >= pathRect.Right - Tolerance && control.Rect.Right <= panelRect.Right + Tolerance, $"{control.Slot.GetType().Name} at {control.Rect} is clipped or on the path, which ends at {pathRect.Right}; the header ends at {panelRect.Right}."));
        Assert.True(pathRect.Right <= panelRect.Right + Tolerance);
        AssertWholeFileReachable(view, panel, shown);
    });

    private void AssertWholeFileReachable(DiffView view, DiffHeaderPanel panel, List<(UIElement Slot, Rect Rect)> shown)
    {
        var toggle = (FrameworkElement)view.FindName("WholeFileButton");

        if (panel.FoldedIds.Contains(DiffHeaderFold.WholeFile))
        {
            Assert.Contains(Vm.WholeFileToolTip, Vm.BuildMoreMenu(panel.FoldedIds).Select(item => item.Header));
            return;
        }

        Assert.Contains(shown, control => control.Slot is Border { Child: var inner } && ReferenceEquals(inner, toggle));
        Assert.True(toggle.ActualWidth > 0);
    }

    // The three texts of the path, from the left: the folder, the file name without its extension, and the extension.
    private static (DiffHeaderPathTextPanel Texts, TextBlock Directory, TextBlock Stem, TextBlock Extension) PathTexts(DiffHeaderPanel panel)
    {
        DiffHeaderPathTextPanel texts = Descendants<DiffHeaderPathTextPanel>(panel).Single();
        return (texts, (TextBlock)texts.Children[0], (TextBlock)texts.Children[1], (TextBlock)texts.Children[2]);
    }

    // The width a text takes when nothing limits it.
    private static double NaturalWidth(TextBlock text)
    {
        var probe = new TextBlock
        {
            Text = text.Text,
            FontFamily = text.FontFamily,
            FontSize = text.FontSize,
            FontWeight = text.FontWeight,
            LineHeight = text.LineHeight,
            LineStackingStrategy = text.LineStackingStrategy,
        };
        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return probe.DesiredSize.Width;
    }

    [Theory]
    [InlineData(360)]
    [InlineData(500)]
    [InlineData(800)]
    public Task The_path_trims_the_folder_before_the_file_name_and_never_clips_the_extension(double width) => wpf.RunAsync(async () =>
    {
        DiffView view = await OpenAsync(width, LongPath, false);
        (DiffHeaderPathTextPanel texts, TextBlock directory, TextBlock stem, TextBlock extension) = PathTexts(HeaderOf(view));
        Rect pathRect = RectIn(Descendants<DiffHeaderPathPanel>(view).Single(), view);

        Assert.Equal(".cs", extension.Text);
        Assert.Equal(NaturalWidth(extension), extension.ActualWidth, Tolerance);
        Assert.True(RectIn(extension, view).Right <= pathRect.Right + Tolerance, "The extension is cut off by the end of the path.");
        Assert.True(directory.Visibility == Visibility.Collapsed || directory.ActualWidth >= texts.MinFolderWidth - Tolerance, "The folder shows as a sliver.");
        Assert.True(RectIn(directory, view).Right <= RectIn(stem, view).Left + Tolerance, "The folder runs into the file name.");

        if (directory.Visibility == Visibility.Visible)
        {
            Assert.Equal(NaturalWidth(stem), stem.ActualWidth, Tolerance);
        }
    });

    [Theory]
    [InlineData(360)]
    [InlineData(280)]
    public Task A_file_name_that_does_not_fit_ends_in_an_ellipsis_before_its_extension_and_nothing_is_clipped(double width) => wpf.RunAsync(async () =>
    {
        DiffView view = await OpenAsync(width, LongNamePath, false);
        (DiffHeaderPathTextPanel texts, TextBlock directory, TextBlock stem, TextBlock extension) = PathTexts(HeaderOf(view));
        Rect pathRect = RectIn(Descendants<DiffHeaderPathPanel>(view).Single(), view);

        Assert.Equal(LongName, stem.Text);
        Assert.Equal(".cs", extension.Text);
        Assert.Equal(TextTrimming.CharacterEllipsis, stem.TextTrimming);
        Assert.True(stem.ActualWidth < NaturalWidth(stem) - Tolerance, "The name fits, so the test does not reach the trimming.");
        Assert.Equal(Visibility.Collapsed, directory.Visibility);
        Assert.Equal(NaturalWidth(extension), extension.ActualWidth, Tolerance);
        Assert.True(RectIn(stem, view).Left >= pathRect.Left - Tolerance && RectIn(stem, view).Right <= RectIn(extension, view).Left + Tolerance);
        Assert.True(RectIn(extension, view).Right <= pathRect.Right + Tolerance);
        Assert.All(new[] { stem, extension }, text => Assert.Null(LayoutInformation.GetLayoutClip(text)));
        Assert.Equal(LongNamePath, texts.ToolTip);
    });

    [Fact]
    public Task A_header_that_fits_shows_every_control_with_its_label() => wpf.RunAsync(async () =>
    {
        DiffView view = await OpenAsync(WidestWidth, DiffSamples.Path, false);
        DiffHeaderPanel panel = HeaderOf(view);

        Assert.Empty(panel.FoldedIds);
        Assert.False(DiffHeaderPanel.GetIsCompact(panel));
        Assert.All(Descendants<TextBlock>(view).Where(text => text.Text is "Inline" or "Split" or "Ignore whitespace"), text => Assert.Equal(Visibility.Visible, text.Visibility));
    });

    [Fact]
    public Task Narrowing_turns_the_labels_into_icons_before_it_folds_a_control_and_folds_in_a_fixed_order() => wpf.RunAsync(async () =>
    {
        DiffView view = await OpenAsync(WidestWidth, DiffSamples.Path, false);
        DiffHeaderPanel panel = HeaderOf(view);
        var compactWithoutFolds = new List<double>();
        int mostFolded = 0;

        for (double width = WidestWidth; width >= NarrowestWidth; width -= WidthStep)
        {
            await LayOutAsync(view, width);
            IReadOnlyList<string> folded = panel.FoldedIds;

            Assert.Equal(FoldOrder.Take(folded.Count), folded);
            Assert.True(folded.Count >= mostFolded, $"A control came back at {width} after it had folded.");
            Assert.True(folded.Count == 0 || DiffHeaderPanel.GetIsCompact(panel), $"A control folded at {width} while the labels were still shown.");
            mostFolded = folded.Count;

            if (DiffHeaderPanel.GetIsCompact(panel) && folded.Count == 0)
            {
                compactWithoutFolds.Add(width);
            }
        }

        Assert.NotEmpty(compactWithoutFolds);
        Assert.True(mostFolded > 0, "The header never folded a control, so the test does not reach a narrow header.");
    });

    [Fact]
    public Task Widening_the_header_again_brings_back_the_labels_and_the_folded_controls() => wpf.RunAsync(async () =>
    {
        DiffView view = await OpenAsync(WidestWidth, DiffSamples.Path, false);
        DiffHeaderPanel panel = HeaderOf(view);
        await LayOutAsync(view, NarrowestWidth);

        Assert.NotEmpty(panel.FoldedIds);

        await LayOutAsync(view, WidestWidth);

        Assert.Empty(panel.FoldedIds);
        Assert.False(DiffHeaderPanel.GetIsCompact(panel));
        Assert.All(panel.Children.Cast<UIElement>(), child => Assert.NotEqual(Visibility.Collapsed, child.Visibility));
    });

    [Fact]
    public Task The_compact_header_keeps_the_labels_as_tooltips_and_shows_icons_instead() => wpf.RunAsync(async () =>
    {
        DiffView view = await OpenAsync(WidestWidth, DiffSamples.Path, false);
        DiffHeaderPanel panel = HeaderOf(view);
        double width = WidestWidth;

        while (!DiffHeaderPanel.GetIsCompact(panel) && width > NarrowestWidth)
        {
            width -= WidthStep;
            await LayOutAsync(view, width);
        }

        var whitespace = (FrameworkElement)view.FindName("WhitespaceButton");
        var context = (FrameworkElement)view.FindName("ContextButton");

        Assert.True(DiffHeaderPanel.GetIsCompact(panel));
        Assert.Contains("Ignore whitespace", (string)whitespace.ToolTip, StringComparison.Ordinal);
        Assert.Contains("Context: 3", (string)context.ToolTip, StringComparison.Ordinal);
        Assert.All(Descendants<TextBlock>(view).Where(text => text.Text is "Inline" or "Split" or "Ignore whitespace" or "Context: 3"), text => Assert.Equal(Visibility.Collapsed, text.Visibility));
        Assert.All(new[] { whitespace, context }, button => Assert.Contains(Descendants<Wpf.Ui.Controls.SymbolIcon>(button), icon => icon.Visibility == Visibility.Visible && icon.ActualWidth > 0));
    });

    [Fact]
    public Task The_more_menu_lists_every_folded_control_in_header_order_above_its_own_entries() => wpf.RunAsync(async () =>
    {
        await OpenAsync(WidestWidth, DiffSamples.Path, false);
        List<string> headers = Vm.BuildMoreMenu(FoldOrder).Where(item => !item.IsSeparator).Select(item => item.Header).ToList();
        string[] expected = ["Inline", "Split", Vm.WhitespaceLabel, Vm.ContextLabel, "Previous change", "Next change", Vm.WholeFileToolTip];

        Assert.Equal(expected, headers.Take(expected.Length));
        Assert.Contains("Open file", headers.Skip(expected.Length));
        Assert.Equal(Vm.IsInline, Vm.BuildMoreMenu(FoldOrder).Single(item => item.Header == "Inline").IsChecked);
        Assert.Equal(Vm.IsSplit, Vm.BuildMoreMenu(FoldOrder).Single(item => item.Header == "Split").IsChecked);
        Assert.Equal(Vm.BuildWhitespaceMenu().Select(item => item.Header), Vm.BuildMoreMenu(FoldOrder).Single(item => item.Header == Vm.WhitespaceLabel).Children.Select(item => item.Header));
    });

    [Fact]
    public Task Every_control_the_header_folds_has_an_entry_in_the_more_menu() => wpf.RunAsync(async () =>
    {
        DiffView view = await OpenAsync(NarrowestWidth, DiffSamples.Path, false);
        DiffHeaderPanel panel = HeaderOf(view);
        int own = Vm.BuildMoreMenu().Count(item => !item.IsSeparator);
        int folded = Vm.BuildMoreMenu(panel.FoldedIds).Count(item => !item.IsSeparator);

        Assert.NotEmpty(panel.FoldedIds);
        Assert.Equal(own + panel.FoldedIds.Sum(EntriesOf), folded);
        Assert.All(panel.FoldedIds, id => Assert.NotEqual(Visibility.Visible, SlotOf(panel, id).Visibility));
    });

    // The Mode and Changes controls hold two buttons each, which the menu lists one by one.
    private static int EntriesOf(string id)
    {
        return id is DiffHeaderFold.Mode or DiffHeaderFold.Changes ? 2 : 1;
    }

    private static UIElement SlotOf(DiffHeaderPanel panel, string id)
    {
        return panel.Children.Cast<UIElement>().Single(child => DiffHeaderPanel.GetFoldId(child) == id);
    }

    [Fact]
    public Task The_more_menu_of_a_header_that_fits_has_no_folded_entries() => wpf.RunAsync(async () =>
    {
        DiffView view = await OpenAsync(WidestWidth, DiffSamples.Path, false);
        DiffHeaderPanel panel = HeaderOf(view);

        Assert.Empty(panel.FoldedIds);
        Assert.Equal(Vm.BuildMoreMenu().Select(item => item.Header), Vm.BuildMoreMenu(panel.FoldedIds).Select(item => item.Header));
        Assert.DoesNotContain("Previous change", Vm.BuildMoreMenu(panel.FoldedIds).Select(item => item.Header));
    });

    [Fact]
    public Task The_context_button_is_disabled_with_a_reason_while_the_whole_file_is_shown() => wpf.RunAsync(async () =>
    {
        DiffView view = await OpenAsync(WidestWidth, DiffSamples.Path, true);
        var context = (Wpf.Ui.Controls.Button)view.FindName("ContextButton");

        Assert.True(Vm.IsWholeFile);
        Assert.False(context.IsEnabled);
        Assert.Equal(ContextInactiveReason, context.ToolTip);
        Assert.True(ToolTipService.GetShowOnDisabled(context));

        Vm.ToggleWholeFileCommand.Execute(null);
        view.UpdateLayout();

        Assert.True(context.IsEnabled);
        Assert.NotEqual(ContextInactiveReason, context.ToolTip);
        Assert.Contains(Vm.ContextLabel, (string)context.ToolTip, StringComparison.Ordinal);
    });

    [Fact]
    public Task The_folded_context_entry_is_disabled_with_the_same_reason_while_the_whole_file_is_shown() => wpf.RunAsync(async () =>
    {
        await OpenAsync(NarrowestWidth, DiffSamples.Path, true);
        MenuItemModel entry = Vm.BuildMoreMenu([DiffHeaderFold.Context]).Single(item => item.Header == Vm.ContextLabel);

        Assert.False(entry.IsEnabled);
        Assert.Equal(ContextInactiveReason, entry.DisabledReason);

        Vm.ToggleWholeFileCommand.Execute(null);

        Assert.True(Vm.BuildMoreMenu([DiffHeaderFold.Context]).Single(item => item.Header == Vm.ContextLabel).IsEnabled);
    });
}
