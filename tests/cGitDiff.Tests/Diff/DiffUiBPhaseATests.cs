using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Menus;
using cGitDiff.Settings;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Support;
using CommunityToolkit.Mvvm.Input;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the ui-b rows of the diff that need no new shared key: UI-B-32, UI-B-34, UI-B-39, UI-B-41, UI-B-42, UI-B-46 and UI-B-48.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffUiBPhaseATests : IDisposable
{
    private const double Width = 1000;
    private const double Height = 600;
    private const double HeaderMinHeight = 44;
    private const double CodeFontSize = 12.5;
    private const int RulerWidth = 12;
    private const int RulerHeight = 200;
    private const int RulerRows = 50;
    private const string BlameGroup = "file.history";
    private const int BlameOrder = 100;
    private const string Separator = "-";

    private readonly WpfAppFixture wpf;

    public DiffUiBPhaseATests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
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

    private sealed class FixedContributor : IMenuFileContributor
    {
        public IReadOnlyList<MenuItemModel> GetItems(MenuFileContext context)
        {
            return
            [
                new MenuItemModel { Header = "Blame", Group = BlameGroup, Order = BlameOrder },
                new MenuItemModel { Header = "File history", Group = BlameGroup, Order = BlameOrder + 1 },
            ];
        }
    }

    [Fact]
    public void The_code_font_size_defaults_to_the_demo_12_and_a_half()
    {
        Assert.Equal(CodeFontSize, DiffSettings.DefaultCodeFontSize);
        Assert.Equal(CodeFontSize, new DiffSettings().CodeFontSize);
    }

    [Fact]
    public async Task The_more_menu_follows_the_demo_order_with_blame_and_history_first_and_the_display_toggles_last()
    {
        using var harness = new DiffViewModelHarness(null, [new FixedContributor()]);
        await harness.LoadAsync(harness.Unstaged);

        string[] headers = harness.ViewModel.BuildMoreMenu().Select(item => item.IsSeparator ? Separator : item.Header).ToArray();

        Assert.Equal(
            ["Blame", "File history", Separator, "Open file", "Open in external diff tool", "Copy patch", "Save patch…", "Copy path", Separator, "Word-level highlights", "Syntax highlighting"],
            headers);
    }

    [Fact]
    public async Task The_display_toggles_show_the_saved_state_and_flip_it()
    {
        using var harness = new DiffViewModelHarness();
        await harness.LoadAsync(harness.Unstaged);
        harness.ViewModel.AttachToSettings();
        MenuItemModel Item(string header) => harness.ViewModel.BuildMoreMenu().Single(item => item.Header == header);
        Assert.True(Item("Word-level highlights").IsChecked);
        Assert.True(Item("Syntax highlighting").IsChecked);

        Item("Word-level highlights").Command!.Execute(null);
        Item("Syntax highlighting").Command!.Execute(null);

        Assert.False(harness.Settings.Get<DiffSettings>().WordDiff);
        Assert.False(harness.Settings.Get<DiffSettings>().SyntaxHighlighting);
        Assert.False(Item("Word-level highlights").IsChecked);
        Assert.False(Item("Syntax highlighting").IsChecked);
        harness.ViewModel.DetachFromSettings();
    }

    [Fact]
    public async Task Copy_path_puts_the_path_of_the_shown_file_on_the_clipboard()
    {
        using var harness = new DiffViewModelHarness();
        await harness.LoadAsync(harness.Unstaged);

        harness.ViewModel.BuildMoreMenu().Single(item => item.Header == "Copy path").Command!.Execute(null);

        Assert.Equal([DiffSamples.Path], harness.Clipboard.Copied);
    }

    [Theory]
    [InlineData(true, "⇕ 35 unchanged lines — click to expand")]
    [InlineData(false, "⇕ 35 unchanged lines")]
    public void A_collapsed_row_reads_as_the_demo_says_and_only_asks_for_a_click_when_it_can_open(bool canExpand, string expected)
    {
        var request = new DiffExpandRequest(0, DiffExpandDirection.All);
        var item = new DiffGapRowItem(0, "35 unchanged lines", canExpand, true, true, request, request, request, new RelayCommand(() =>
        {
        }));

        Assert.Equal(expected, item.RowText);
    }

    [Fact]
    public Task Clicking_anywhere_on_a_collapsed_row_expands_all_of_it() => wpf.RunAsync(async () =>
    {
        var seen = new List<DiffExpandRequest>();
        var up = new DiffExpandRequest(0, DiffExpandDirection.Up);
        var down = new DiffExpandRequest(0, DiffExpandDirection.Down);
        var all = new DiffExpandRequest(0, DiffExpandDirection.All);
        var item = new DiffGapRowItem(0, "9 unchanged lines", true, true, true, up, down, all, new RelayCommand<DiffExpandRequest>(request => seen.Add(request!)));
        var view = new DiffGapRowView { DataContext = item };

        await LayOutAsync(view);

        var click = (System.Windows.Input.MouseBinding)((Grid)view.FindName("RowArea")).InputBindings[0];
        Assert.Equal(System.Windows.Input.MouseAction.LeftClick, click.MouseAction);
        click.Command.Execute(click.CommandParameter);
        Assert.Equal([all], seen);
    });

    [Fact]
    public Task The_header_is_44_tall_at_least_with_the_demo_padding_and_the_stats_are_one_12px_run() => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        harness.ViewModel.Source = DiffSamples.TwoHunks();
        var view = new DiffView { DataContext = harness.ViewModel };

        await LayOutAsync(view);

        var header = (Border)((Grid)view.Content).Children[0];
        Assert.True(header.ActualHeight >= HeaderMinHeight);
        Assert.Equal((Thickness)Application.Current.Resources["DiffHeaderPadding"], header.Padding);
        TextBlock stats = Descendants<TextBlock>(header).Single(block => block.Inlines.OfType<Run>().Count() == 3);
        Assert.Equal("+2 −2", string.Concat(stats.Inlines.OfType<Run>().Select(run => run.Text)));
        Assert.Equal((double)Application.Current.Resources["FontSizeCaption"], stats.FontSize);
    });

    [Fact]
    public Task The_overview_ruler_draws_no_viewport_box_so_an_empty_ruler_is_one_flat_column() => wpf.RunAsync(async () =>
    {
        var ruler = new DiffOverviewRuler { Width = RulerWidth, Height = RulerHeight };
        ruler.SetMarks([], RulerRows);
        await LayOutAsync(ruler);

        DrawingRecording recording = DrawingRecording.Of(ruler);

        double middle = RulerWidth / 2.0;
        RecordedShape track = Assert.Single(recording.Shapes, shape => shape.Bounds.Left <= middle && middle <= shape.Bounds.Right);
        Assert.Equal(new Rect(0, 0, RulerWidth, RulerHeight), track.Bounds);
    });

    [Fact]
    public Task Comments_are_italic_and_other_code_is_not() => wpf.RunAsync(async () =>
    {
        DiffPaneModel model = DiffPaneLayoutKit.ModelOf(DiffPaneLayoutKit.Code(1), DiffPaneLayoutKit.Code(2));
        var texts = new[] { "// a comment", "int count = 1;" };
        var withText = new DiffPaneModel(texts, model.Rows);
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(withText, Height);

        pane.SetSyntax("Sample.cs", true);
        await DiffPaneLayoutKit.LayOutAsync(pane, Height);

        VisualLine comment = pane.TextArea.TextView.VisualLines[0];
        VisualLine code = pane.TextArea.TextView.VisualLines[1];
        Assert.Contains(comment.Elements, element => element.TextRunProperties.Typeface.Style == FontStyles.Italic);
        Assert.DoesNotContain(code.Elements, element => element.TextRunProperties.Typeface.Style == FontStyles.Italic);
    });
}
