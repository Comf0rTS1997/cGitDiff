using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Tests.App;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the long side of a split diff in a narrow host: its line ends could not be scrolled to, because the short side kept handing back its own smaller range.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffHorizontalScrollTests : IDisposable
{
    private const double Width = 760;
    private const double Height = 420;
    private const int AddedLines = 72;
    private const int ShortestLine = 40;
    private const int LineSpread = 90;
    private const int LengthStep = 3;
    private const int FileLines = 200;
    private const int SettlePasses = 4;
    private const int WheelNotches = 4;
    private const double VerticalStep = 300;
    private const double BeyondTheEnd = 100000;
    private const int OneNotch = 120;
    private const int CharactersPerNotch = 3;
    private const double Tolerance = 0.5;

    private readonly WpfAppFixture wpf;

    public DiffHorizontalScrollTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        wpf.RunAsync(DiffPaneLayoutKit.Forget).Wait();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    // One hunk of lines of different lengths on one side and nothing, or two short lines, on the other, the way a big addition looks.
    private static DiffFile Hunk(bool longLinesAreAdded)
    {
        var text = new StringBuilder();
        text.Append("diff --git a/f.cs b/f.cs\nindex 1111111..2222222 100644\n--- a/f.cs\n+++ b/f.cs\n");
        text.Append($"@@ -10,{(longLinesAreAdded ? 8 : 78)} +10,{(longLinesAreAdded ? 78 : 8)} @@\n line 10\n line 11\n line 12\n");
        char longMark = longLinesAreAdded ? '+' : '-';
        char shortMark = longLinesAreAdded ? '-' : '+';
        text.Append($"{shortMark}short a\n{shortMark}short b\n");

        for (int i = 0; i < AddedLines; i++)
        {
            text.Append(longMark).Append(new string('x', ShortestLine + (i * LengthStep % LineSpread))).Append(" end").Append(i).Append('\n');
        }

        text.Append(" line 85\n line 86\n line 87\n");
        return DiffGitParser.Parse(Encoding.UTF8.GetBytes(text.ToString())).Single();
    }

    // Every case runs with the unchanged regions shown, which is what a user sees by default, and collapsed.
    public static TheoryData<DiffViewMode, bool> Views => new()
    {
        { DiffViewMode.Inline, true },
        { DiffViewMode.Inline, false },
        { DiffViewMode.Split, true },
        { DiffViewMode.Split, false },
    };

    public static TheoryData<bool, bool> Sides => new()
    {
        { true, true },
        { true, false },
        { false, true },
        { false, false },
    };

    public static TheoryData<bool> Layouts => new() { true, false };

    private async Task<(DiffTextHost Host, Border Root)> ShowAsync(DiffViewModelHarness harness, DiffViewMode mode, bool longLinesAreAdded, bool isWholeFile)
    {
        DiffPaneLayoutKit.WearAvalonTemplate();
        harness.Diffs.Response = Hunk(longLinesAreAdded);
        harness.Contents.Sides[DiffSide.New] = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(1, FileLines).Select(i => $"line {i}\n")));
        harness.ViewModel.Mode = mode;
        await harness.LoadShowingAsync(harness.Unstaged, isWholeFile);
        var root = new Border { Child = new DiffView { DataContext = harness.ViewModel }, Width = Width, Height = Height };
        root.Measure(new Size(Width, Height));
        root.Arrange(new Rect(0, 0, Width, Height));
        root.UpdateLayout();
        var host = (DiffTextHost)((DiffView)root.Child).FindName("TextHost");
        Assert.Equal(mode == DiffViewMode.Split, host.SecondaryPane is not null);
        await SettleAsync(root);
        return (host, root);
    }

    private static async Task SettleAsync(FrameworkElement root)
    {
        for (int pass = 0; pass < SettlePasses; pass++)
        {
            root.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.Render);
        }
    }

    private static double WidestVisibleLine(DiffTextPane pane)
    {
        return pane.TextArea.TextView.VisualLines.Max(line => line.TextLines.Max(text => text.WidthIncludingTrailingWhitespace));
    }

    private static double ViewportWidth(DiffTextPane pane)
    {
        return ((IScrollInfo)pane.TextArea.TextView).ViewportWidth;
    }

    [Theory]
    [MemberData(nameof(Sides))]
    public Task The_end_of_the_longest_line_is_reachable_on_the_long_side_of_a_narrow_split_view(bool longLinesAreAdded, bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, DiffViewMode.Split, longLinesAreAdded, isWholeFile);
        DiffTextPane longSide = longLinesAreAdded ? host.SecondaryPane! : host.PrimaryPane!;

        longSide.ScrollLeftTo(longSide.MaxScrollLeft);
        await SettleAsync(root);

        Assert.True(longSide.MaxScrollLeft > 0, "The long side has nothing to scroll to, so the test shows nothing.");
        Assert.Equal(longSide.MaxScrollLeft, longSide.ScrollLeft, Tolerance);
        Assert.True(longSide.ScrollLeft + ViewportWidth(longSide) >= WidestVisibleLine(longSide) - Tolerance, "The end of the longest line is still out of view.");
    });

    [Theory]
    [MemberData(nameof(Sides))]
    public Task The_long_side_keeps_its_horizontal_place_while_either_pane_is_scrolled_down(bool longLinesAreAdded, bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, DiffViewMode.Split, longLinesAreAdded, isWholeFile);
        DiffTextPane longSide = longLinesAreAdded ? host.SecondaryPane! : host.PrimaryPane!;
        DiffTextPane shortSide = longLinesAreAdded ? host.PrimaryPane! : host.SecondaryPane!;
        longSide.ScrollLeftTo(BeyondTheEnd);
        await SettleAsync(root);
        double place = longSide.ScrollLeft;

        longSide.ScrollTopTo(VerticalStep);
        await SettleAsync(root);

        Assert.Equal(place, longSide.ScrollLeft, Tolerance);
        Assert.True(place < BeyondTheEnd, "The pane was left past its end, so the test shows nothing.");

        for (int notch = 0; notch < WheelNotches; notch++)
        {
            ((IScrollInfo)shortSide.TextArea.TextView).MouseWheelDown();
        }

        await SettleAsync(root);

        Assert.Equal(place, longSide.ScrollLeft, Tolerance);
        Assert.Equal(longSide.ScrollTop, shortSide.ScrollTop, Tolerance);
        Assert.True(shortSide.ScrollTop > VerticalStep, "The wheel did not move the short side, so the test shows nothing.");
        Assert.Equal(longSide.ScrollTop, longSide.VerticalOffset, Tolerance);
        Assert.Equal(longSide.ScrollLeft, longSide.HorizontalOffset, Tolerance);
    });

    [Theory]
    [MemberData(nameof(Layouts))]
    public Task The_short_side_shows_as_much_of_the_shared_place_as_it_has_and_never_holds_the_long_side_back(bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, DiffViewMode.Split, true, isWholeFile);
        DiffTextPane longSide = host.SecondaryPane!;
        DiffTextPane shortSide = host.PrimaryPane!;
        int changes = 0;
        longSide.TextArea.TextView.ScrollOffsetChanged += (_, _) => changes++;

        longSide.ScrollLeftTo(longSide.MaxScrollLeft);
        await SettleAsync(root);
        int afterTheMove = changes;
        await SettleAsync(root);

        Assert.True(shortSide.ScrollLeft <= shortSide.MaxScrollLeft + Tolerance);
        Assert.Equal(afterTheMove, changes);
        Assert.Equal(longSide.MaxScrollLeft, longSide.ScrollLeft, Tolerance);
    });

    [Theory]
    [MemberData(nameof(Layouts))]
    public Task An_inline_view_keeps_its_horizontal_place_while_it_is_scrolled_down(bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, DiffViewMode.Inline, true, isWholeFile);
        DiffTextPane pane = host.PrimaryPane!;
        pane.ScrollTopTo(VerticalStep);
        await SettleAsync(root);
        pane.ScrollLeftTo(pane.MaxScrollLeft);
        await SettleAsync(root);
        double place = pane.ScrollLeft;

        pane.ScrollTopTo(2 * VerticalStep);
        await SettleAsync(root);

        Assert.True(place > 0, "The pane has nothing to scroll to, so the test shows nothing.");
        Assert.Equal(place, pane.ScrollLeft, Tolerance);
    });

    private static MouseWheelEventArgs Wheel(int delta, object source)
    {
        return new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent, Source = source };
    }

    [Theory]
    [MemberData(nameof(Views))]
    public Task A_horizontal_scroll_bar_shows_on_every_pane_that_is_wider_than_its_view(DiffViewMode mode, bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, mode, true, isWholeFile);

        DiffTextPane[] wide = new[] { host.PrimaryPane, host.SecondaryPane }.OfType<DiffTextPane>().Where(pane => pane.MaxScrollLeft > Tolerance).ToArray();

        Assert.NotEmpty(wide);
        Assert.All(wide, pane => Assert.Equal(Visibility.Visible, ((ScrollViewer)pane.Template.FindName("PART_ScrollViewer", pane)).ComputedHorizontalScrollBarVisibility));
    });

    [Theory]
    [MemberData(nameof(Views))]
    public Task Shift_and_the_wheel_scroll_the_diff_sideways_by_a_few_characters_a_notch(DiffViewMode mode, bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, mode, true, isWholeFile);
        DiffTextPane wide = host.SecondaryPane ?? host.PrimaryPane!;
        wide.ScrollTopTo(VerticalStep);
        await SettleAsync(root);
        double top = wide.ScrollTop;
        double notch = CharactersPerNotch * wide.TextArea.TextView.WideSpaceWidth;
        host.HorizontalWheel.Modifiers = () => ModifierKeys.Shift;
        MouseWheelEventArgs down = Wheel(-OneNotch, wide.TextArea.TextView);

        host.RaiseEvent(down);
        await SettleAsync(root);

        Assert.True(down.Handled, "The wheel was left to scroll vertically.");
        Assert.Equal(notch, wide.ScrollLeft, Tolerance);
        Assert.Equal(top, wide.ScrollTop, Tolerance);

        host.RaiseEvent(Wheel(OneNotch, wide.TextArea.TextView));
        await SettleAsync(root);

        Assert.Equal(0, wide.ScrollLeft, Tolerance);
    });

    [Theory]
    [MemberData(nameof(Layouts))]
    public Task Shift_and_the_wheel_over_the_short_side_still_move_the_long_side_and_keep_both_aligned(bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, DiffViewMode.Split, true, isWholeFile);
        DiffTextPane longSide = host.SecondaryPane!;
        DiffTextPane shortSide = host.PrimaryPane!;
        host.HorizontalWheel.Modifiers = () => ModifierKeys.Shift;

        host.RaiseEvent(Wheel(-OneNotch, shortSide.TextArea.TextView));
        await SettleAsync(root);

        Assert.True(longSide.ScrollLeft > 0, "The long side did not move.");
        Assert.Equal(Math.Min(longSide.ScrollLeft, shortSide.MaxScrollLeft), shortSide.ScrollLeft, Tolerance);
    });

    [Theory]
    [MemberData(nameof(Views))]
    public Task The_sideways_wheel_of_a_mouse_or_touchpad_scrolls_right_for_a_positive_turn_and_left_for_a_negative_one(DiffViewMode mode, bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, Border root) = await ShowAsync(harness, mode, true, isWholeFile);
        DiffTextPane wide = host.SecondaryPane ?? host.PrimaryPane!;
        wide.ScrollTopTo(VerticalStep);
        await SettleAsync(root);
        double notch = CharactersPerNotch * wide.TextArea.TextView.WideSpaceWidth;

        host.HorizontalWheel.Scroll(2);
        await SettleAsync(root);

        Assert.Equal(2 * notch, wide.ScrollLeft, Tolerance);

        host.HorizontalWheel.Scroll(-1);
        await SettleAsync(root);

        Assert.Equal(notch, wide.ScrollLeft, Tolerance);

        host.HorizontalWheel.Scroll(-BeyondTheEnd);
        await SettleAsync(root);

        Assert.Equal(0, wide.ScrollLeft, Tolerance);
    });

    [Theory]
    [MemberData(nameof(Layouts))]
    public Task Without_shift_the_wheel_is_left_to_scroll_the_diff_vertically(bool isWholeFile) => wpf.RunAsync(async () =>
    {
        using var harness = new DiffViewModelHarness();
        (DiffTextHost host, _) = await ShowAsync(harness, DiffViewMode.Inline, true, isWholeFile);
        host.HorizontalWheel.Modifiers = () => ModifierKeys.None;
        MouseWheelEventArgs down = Wheel(-OneNotch, host.PrimaryPane!.TextArea.TextView);

        host.RaiseEvent(down);

        Assert.False(down.Handled);
        Assert.Equal(0, host.PrimaryPane.ScrollLeft, Tolerance);
    });
}
