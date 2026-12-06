using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Diff;
using cGitDiff.Tests.App;
using ICSharpCode.AvalonEdit.Search;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the verifier findings C5, D4 and S12; views are built on the shared dispatcher and never shown.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffVerifierFixUiTests : IDisposable
{
    private const double Width = 1000;
    private const double Height = 600;
    private const double RulerWidth = 12;
    private const double RulerHeight = 300;
    private const int RulerRows = 100;
    private const string SearchStyleKey = "SearchPanelStyle";
    private const string SearchMarkerKey = "SearchPanelMarkerBrush";

    private readonly WpfAppFixture wpf;
    private readonly DiffViewModelHarness harness = new();

    public DiffVerifierFixUiTests(WpfAppFixture wpf)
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

    private static DiffTextHost HostOf(DiffView view)
    {
        return (DiffTextHost)view.FindName("TextHost");
    }

    private async Task<DiffView> StagingViewAsync(DiffViewMode mode)
    {
        harness.ViewModel.IsStagingMode = true;
        harness.ViewModel.Mode = mode;
        harness.ViewModel.Source = DiffSamples.TwoHunks();
        harness.ViewModel.StagingSide = DiffStagingSide.Unstaged;
        var view = new DiffView { DataContext = harness.ViewModel };
        await LayOutAsync(view);
        return view;
    }

    private static double YOfRow(DiffTextPane pane, int row)
    {
        return pane.TextArea.TextView.GetVisualTopByDocumentLine(row + 1) - pane.TextArea.TextView.VerticalOffset + 2;
    }

    [Fact]
    public Task A_click_in_the_gutter_asks_the_pane_for_keyboard_focus() => wpf.RunAsync(async () =>
    {
        DiffView view = await StagingViewAsync(DiffViewMode.Inline);
        DiffTextPane pane = HostOf(view).PrimaryPane!;

        pane.Gutter.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonDownEvent,
            Source = pane.Gutter,
        });

        Assert.Equal(1, pane.FocusRequests);
    });

    [Fact]
    public Task A_click_on_a_change_line_picks_it_and_one_on_a_context_line_picks_nothing_but_the_pane_still_takes_focus() => wpf.RunAsync(async () =>
    {
        DiffView view = await StagingViewAsync(DiffViewMode.Inline);
        DiffTextPane pane = HostOf(view).PrimaryPane!;
        int addedRow = Array.FindIndex(pane.Model!.Rows, row => row.Change == DiffRowChange.Added);
        int contextRow = Array.FindIndex(pane.Model.Rows, row => row.Kind == DiffRowKind.Code && row.Change == DiffRowChange.None);

        Assert.False(pane.Gutter.HandleClick(YOfRow(pane, contextRow), false));
        Assert.False(harness.ViewModel.HasSelection);
        Assert.True(pane.Gutter.HandleClick(YOfRow(pane, addedRow), false));

        Assert.True(harness.ViewModel.HasSelection);
        Assert.True(harness.ViewModel.CanStageSelection);
    });

    [Fact]
    public Task The_two_split_panes_each_take_focus_when_their_own_gutter_is_clicked() => wpf.RunAsync(async () =>
    {
        DiffView view = await StagingViewAsync(DiffViewMode.Split);
        DiffTextHost host = HostOf(view);

        host.SecondaryPane!.Gutter.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonDownEvent,
            Source = host.SecondaryPane.Gutter,
        });

        Assert.Equal((0, 1), (host.PrimaryPane!.FocusRequests, host.SecondaryPane.FocusRequests));
    });

    [Fact]
    public Task A_point_of_the_ruler_with_no_mark_on_it_is_still_clickable() => wpf.RunAsync(() =>
    {
        var ruler = new DiffOverviewRuler();
        ruler.SetMarks([new DiffRulerMark(0, 1, DiffRulerKind.Added)], RulerRows);
        ruler.Measure(new Size(RulerWidth, RulerHeight));
        ruler.Arrange(new Rect(0, 0, RulerWidth, RulerHeight));
        ruler.UpdateLayout();

        HitTestResult? empty = VisualTreeHelper.HitTest(ruler, new Point(RulerWidth / 2, RulerHeight * 0.7));
        HitTestResult? beside = VisualTreeHelper.HitTest(ruler, new Point(1, RulerHeight - 1));

        Assert.Same(ruler, empty?.VisualHit);
        Assert.Same(ruler, beside?.VisualHit);
    });

    [Fact]
    public Task A_click_on_empty_ruler_space_asks_for_the_row_under_the_pointer() => wpf.RunAsync(() =>
    {
        var ruler = new DiffOverviewRuler();
        ruler.SetMarks([new DiffRulerMark(0, 1, DiffRulerKind.Added)], RulerRows);
        ruler.Measure(new Size(RulerWidth, RulerHeight));
        ruler.Arrange(new Rect(0, 0, RulerWidth, RulerHeight));
        var requested = new List<int>();
        ruler.RowRequested += (_, row) => requested.Add(row);

        ruler.RequestRowAt(RulerHeight / 2);
        ruler.RequestRowAt(RulerHeight * 0.9);

        Assert.Equal([RulerRows / 2, (int)(RulerRows * 0.9)], requested);
    });

    [Fact]
    public Task The_ruler_of_a_shown_diff_is_hit_in_its_middle() => wpf.RunAsync(async () =>
    {
        DiffView view = await StagingViewAsync(DiffViewMode.Inline);
        DiffOverviewRuler ruler = HostOf(view).Children.OfType<DiffOverviewRuler>().Single();

        HitTestResult? hit = VisualTreeHelper.HitTest(ruler, new Point(ruler.ActualWidth / 2, ruler.ActualHeight - 2));

        Assert.Same(ruler, hit?.VisualHit);
    });

    [Theory]
    [InlineData(DiffViewMode.Inline)]
    [InlineData(DiffViewMode.Split)]
    public Task The_caret_row_tells_the_view_model_which_hunk_it_is_in(DiffViewMode mode) => wpf.RunAsync(async () =>
    {
        DiffView view = await StagingViewAsync(mode);
        DiffTextHost host = HostOf(view);
        DiffTextPane pane = host.SecondaryPane ?? host.PrimaryPane!;
        DiffRow[] rows = pane.Model!.Rows;
        int inFirstHunk = Array.FindIndex(rows, row => row.IsInHunk && row.HunkIndex == 0 && row.IsChange);
        int inSecondHunk = Array.FindIndex(rows, row => row.IsInHunk && row.HunkIndex == 1 && row.IsChange);
        int inGap = Array.FindIndex(rows, row => row.Kind == DiffRowKind.Gap);
        Assert.Equal(DiffViewModel.NoHunk, harness.ViewModel.CaretHunkIndex);

        pane.TextArea.Caret.Line = inSecondHunk + 1;
        Assert.Equal(1, harness.ViewModel.CaretHunkIndex);

        pane.TextArea.Caret.Line = inGap + 1;
        Assert.Equal(DiffViewModel.NoHunk, harness.ViewModel.CaretHunkIndex);

        pane.TextArea.Caret.Line = inFirstHunk + 1;
        Assert.Equal(0, harness.ViewModel.CaretHunkIndex);
    });

    [Fact]
    public Task A_reloaded_diff_forgets_the_caret_hunk_so_a_hunk_command_never_acts_on_a_line_the_user_did_not_pick() => wpf.RunAsync(async () =>
    {
        DiffView view = await StagingViewAsync(DiffViewMode.Inline);
        DiffTextPane pane = HostOf(view).PrimaryPane!;
        pane.TextArea.Caret.Line = Array.FindIndex(pane.Model!.Rows, row => row.IsChange && row.HunkIndex == 1) + 1;
        Assert.Equal(1, harness.ViewModel.CaretHunkIndex);

        harness.ViewModel.Source = DiffSamples.TwoHunks();
        await LayOutAsync(view);

        Assert.Equal(DiffViewModel.NoHunk, harness.ViewModel.CaretHunkIndex);
    });

    [Fact]
    public Task Ctrl_F_in_a_pane_opens_its_find_bar() => wpf.RunAsync(async () =>
    {
        DiffView view = await StagingViewAsync(DiffViewMode.Inline);
        DiffTextPane pane = HostOf(view).PrimaryPane!;
        Assert.True(pane.Search.IsClosed);

        Assert.True(ApplicationCommands.Find.CanExecute(null, pane.TextArea));
        ApplicationCommands.Find.Execute(null, pane.TextArea);

        Assert.False(pane.Search.IsClosed);
    });

    [Fact]
    public Task The_find_bar_finds_text_in_the_diff_and_steps_to_the_next_match() => wpf.RunAsync(async () =>
    {
        DiffView view = await StagingViewAsync(DiffViewMode.Inline);
        DiffTextPane pane = HostOf(view).PrimaryPane!;
        pane.Search.Open();

        pane.Search.SearchPattern = "LINE 40";
        pane.Search.FindNext();

        Assert.Equal("LINE 40", pane.SelectedText);
    });

    [Fact]
    public Task The_find_command_of_the_view_model_opens_the_find_bar_of_the_pane_in_use() => wpf.RunAsync(async () =>
    {
        DiffView view = await StagingViewAsync(DiffViewMode.Split);
        DiffTextHost host = HostOf(view);

        harness.ViewModel.FindCommand.Execute(null);

        Assert.False(host.PrimaryPane!.Search.IsClosed);
        Assert.True(host.SecondaryPane!.Search.IsClosed);
    });

    [Fact]
    public Task The_find_bar_is_themed_by_the_diff_style_and_its_template_has_the_search_box() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        DiffView view = await StagingViewAsync(DiffViewMode.Inline);
        SearchPanel panel = HostOf(view).PrimaryPane!.Search;

        panel.Open();
        Assert.True(panel.ApplyTemplate());
        panel.Measure(new Size(Width, Height));

        Assert.Same(Application.Current.FindResource(SearchStyleKey), panel.Style);
        Assert.Same(Application.Current.FindResource(SearchMarkerKey), panel.MarkerBrush);
        Assert.NotNull(panel.Template.FindName("PART_searchTextBox", panel));
        Assert.Empty(trace.Messages);
    });
}
