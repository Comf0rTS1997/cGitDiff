using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Themes;

namespace cGitDiff.Tests.History;

/// <summary>What the view tests share: a view at a chosen DPI, laid out at a chosen width, and the bounds of its parts.</summary>
internal static class HistoryGlobalReplayViewKit
{
    public const double ViewHeight = 500;
    public static readonly double[] Widths = [600, 900, 1400];

    public static HistoryGlobalView ViewAt(HistoryGlobalViewModel model, double dpi)
    {
        var view = new HistoryGlobalView { DataContext = model };
        ApplyDpi(view, dpi);
        return view;
    }

    /// <summary>Sets the DPI of a visual; the WPF fixture pinned the process default to 100 % first, so every visual made later starts there.</summary>
    public static void ApplyDpi(Visual visual, double scale)
    {
        VisualTreeHelper.SetRootDpi(visual, new DpiScale(scale, scale));
    }

    public static void AddLegend(HistoryGlobalViewModel model)
    {
        model.Legend.Add(new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Default, "main", 120, " default · 120"));
        model.Legend.Add(new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Current, "feature/long-name", 7, " current · 7 not in main"));
        model.Legend.Add(new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Other, "Other branches", 33, " · 33"));
        model.Legend.Add(new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Lost, "Unreachable", 2, " · 2 kept by the reflog"));
    }

    public static FrameworkElement GroupOf(FrameworkElement button)
    {
        return (FrameworkElement)VisualTreeHelper.GetParent(button);
    }

    public static Rect BoundsOf(FrameworkElement element, UIElement ancestor)
    {
        return element.TransformToAncestor(ancestor).TransformBounds(new Rect(element.RenderSize));
    }

    public static double OnePixel(Visual visual)
    {
        return 1 / VisualTreeHelper.GetDpi(visual).DpiScaleX;
    }

    public static async Task LayOutAsync(UIElement element, double width)
    {
        element.Measure(new Size(width, ViewHeight));
        element.Arrange(new Rect(0, 0, width, ViewHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }
}

/// <summary>Where the Replay button and its control sit on a laid-out, never-shown Global view at 100 % and 125 % DPI, and how the control gives way as the view narrows.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalReplayViewLayoutTests
{
    private const double SweepFrom = 1400;
    private const double SweepTo = 500;
    private const double SweepStep = 20;
    private const double FullWidth = 1400;
    private const double Dpi = 1;
    private const double ScaledDpi = 1.25;

    private readonly WpfAppFixture wpf;

    public HistoryGlobalReplayViewLayoutTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Theory]
    [InlineData(Dpi)]
    [InlineData(ScaledDpi)]
    public Task The_replay_button_sits_right_of_the_legend_and_stays_put_while_the_legend_unfolds_upward(double dpi) => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(4);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        HistoryGlobalReplayViewKit.AddLegend(host.Model);
        HistoryGlobalView view = HistoryGlobalReplayViewKit.ViewAt(host.Model, dpi);
        double gap = LayoutRounding.Round(view, ((Thickness)view.FindResource("ThicknessLeftMd")).Left);
        double pixel = HistoryGlobalReplayViewKit.OnePixel(view);

        foreach (double width in HistoryGlobalReplayViewKit.Widths)
        {
            await HistoryGlobalReplayViewKit.LayOutAsync(view, width);
            Rect legend = HistoryGlobalReplayViewKit.BoundsOf(view.Legend, view);
            Rect group = HistoryGlobalReplayViewKit.BoundsOf(HistoryGlobalReplayViewKit.GroupOf(view.ReplayButton), view);

            Assert.True(group.Left >= legend.Right, $"At {width} the button ({group.Left}) starts inside the legend that ends at {legend.Right}.");
            Assert.Equal(legend.Right + gap, group.Left, pixel);
            Assert.Equal(legend.Bottom, group.Bottom, pixel);
            Assert.True(group.Right < HistoryGlobalReplayViewKit.BoundsOf(view.ZoomGroups, view).Left);

            view.IsLegendOpen = true;
            await HistoryGlobalReplayViewKit.LayOutAsync(view, width);
            Rect open = HistoryGlobalReplayViewKit.BoundsOf(view.Legend, view);
            Rect moved = HistoryGlobalReplayViewKit.BoundsOf(HistoryGlobalReplayViewKit.GroupOf(view.ReplayButton), view);

            Assert.Equal(legend.Width, open.Width, pixel);
            Assert.True(open.Height > legend.Height, "The unfolded legend should be taller than the compact line.");
            Assert.Equal(legend.Bottom, open.Bottom, pixel);
            Assert.Equal(group.Left, moved.Left, pixel);
            Assert.False(open.IntersectsWith(moved), $"At {width} the unfolded legend covers the Replay button.");

            view.IsLegendOpen = false;
        }
    });

    [Theory]
    [InlineData(Dpi)]
    [InlineData(ScaledDpi)]
    public Task Every_element_of_the_bottom_row_is_equally_tall_and_the_legend_text_stays_centred(double dpi) => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(12);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        HistoryGlobalReplayViewKit.AddLegend(host.Model);
        HistoryGlobalView view = HistoryGlobalReplayViewKit.ViewAt(host.Model, dpi);
        MotionScope.SetAnimationsOn(view, false);
        await host.EnterAsync();
        await HistoryGlobalReplayViewKit.LayOutAsync(view, FullWidth);
        double expected = LayoutRounding.Round(view, (double)view.FindResource("HistoryGlobalOverlayHeight"));
        double pixel = HistoryGlobalReplayViewKit.OnePixel(view);
        var heights = new Dictionary<string, double>
        {
            ["legend"] = view.Legend.ActualHeight,
            ["replay button"] = HistoryGlobalReplayViewKit.GroupOf(view.ReplayButton).ActualHeight,
            ["replay control"] = view.ReplayControl.ActualHeight,
        };

        foreach ((Border group, int index) in view.ZoomGroups.Children.OfType<Border>().Select((group, index) => (group, index)))
        {
            heights[$"zoom group {index}"] = group.ActualHeight;
        }

        Assert.Equal(5, heights.Count);
        Assert.All(heights, entry => Assert.True(Math.Abs(entry.Value - expected) <= pixel, $"{entry.Key} is {entry.Value} tall, the row height is {expected}."));

        Rect legend = HistoryGlobalReplayViewKit.BoundsOf(view.Legend, view);
        Rect line = HistoryGlobalReplayViewKit.BoundsOf(view.LegendMini, view);
        Assert.Equal(legend.Top + (legend.Height / 2), line.Top + (line.Height / 2), pixel * 2);
    });

    [Theory]
    [InlineData(Dpi)]
    [InlineData(ScaledDpi)]
    public Task Every_part_of_the_open_control_is_whole_or_gone_and_they_give_way_in_order_without_overlapping_the_zoom_group(double dpi) => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(12);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        HistoryGlobalReplayViewKit.AddLegend(host.Model);
        HistoryGlobalView view = HistoryGlobalReplayViewKit.ViewAt(host.Model, dpi);
        MotionScope.SetAnimationsOn(view, false);
        await host.EnterAsync();
        double barWidth = (double)view.FindResource("HistoryGlobalReplayBarWidth");
        double barMin = (double)view.FindResource("HistoryGlobalReplayBarMinWidth");
        double pixel = HistoryGlobalReplayViewKit.OnePixel(view);
        double? textGoneAt = null;
        double? speedGoneAt = null;
        double? barGoneAt = null;
        double? controlGoneAt = null;

        for (double width = SweepFrom; width >= SweepTo; width -= SweepStep)
        {
            await HistoryGlobalReplayViewKit.LayOutAsync(view, width);
            Rect zoom = HistoryGlobalReplayViewKit.BoundsOf(view.ZoomGroups, view);
            Rect quit = HistoryGlobalReplayViewKit.BoundsOf(HistoryGlobalReplayViewKit.GroupOf(view.ReplayButton), view);
            bool controlShown = view.ReplayStrip.ActualWidth > 0;
            bool barShown = controlShown && IsShown(view.ReplayBar);
            bool speedShown = controlShown && IsShown(view.ReplaySpeed);
            bool textShown = controlShown && IsShown(view.ReplayText);

            Assert.True(quit.Right <= zoom.Left && quit.Left >= 0, $"At {width} the Quit button must stay in view and clear of the zoom group.");
            Assert.True(!textShown || speedShown, $"At {width} the text shows without the speed box.");
            Assert.True(!speedShown || barShown, $"At {width} the speed box shows without the bar.");
            Assert.True(!barShown || IsShown(view.ReplayPlayButton), $"At {width} the bar shows without Play.");

            if (controlShown)
            {
                Rect control = HistoryGlobalReplayViewKit.BoundsOf(view.ReplayControl, view);
                Assert.True(control.Right <= zoom.Left + pixel, $"At {width} the replay control ends at {control.Right}, over the zoom group at {zoom.Left}.");
                Assert.True(control.Left >= quit.Right, $"At {width} the control starts left of the Quit button.");
                AssertWhole(view.ReplayPlayButton, width, pixel);
                AssertWhole(view.ReplayBar, width, pixel);
                AssertWhole(view.ReplaySpeed, width, pixel);
                AssertWhole(view.ReplayText, width, pixel);
                Assert.True(!barShown || LayoutInformation.GetLayoutSlot(view.ReplayBar).Width >= barMin - pixel, $"At {width} the bar is below its minimum.");
            }

            textGoneAt ??= textShown ? null : width;
            speedGoneAt ??= speedShown ? null : width;
            barGoneAt ??= barShown ? null : width;
            controlGoneAt ??= controlShown ? null : width;
        }

        await HistoryGlobalReplayViewKit.LayOutAsync(view, FullWidth);

        Assert.Equal(barWidth, LayoutInformation.GetLayoutSlot(view.ReplayBar).Width, pixel);
        Assert.True(IsShown(view.ReplayText), "At the full width the text shows.");
        Assert.True(textGoneAt > speedGoneAt, $"The text should go before the speed box (text at {textGoneAt}, speed at {speedGoneAt}).");
        Assert.True(speedGoneAt > barGoneAt, $"The speed box should go before the bar (speed at {speedGoneAt}, bar at {barGoneAt}).");
        Assert.True(barGoneAt >= controlGoneAt, $"The bar should go before the whole control (bar at {barGoneAt}, control at {controlGoneAt}).");
    });

    [Theory]
    [InlineData(Dpi)]
    [InlineData(ScaledDpi)]
    public Task The_open_control_keeps_its_parts_whole_at_the_five_main_widths(double dpi) => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(12);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        HistoryGlobalReplayViewKit.AddLegend(host.Model);
        HistoryGlobalView view = HistoryGlobalReplayViewKit.ViewAt(host.Model, dpi);
        MotionScope.SetAnimationsOn(view, false);
        await host.EnterAsync();
        double pixel = HistoryGlobalReplayViewKit.OnePixel(view);

        foreach (double width in new[] { 500.0, 640, 700, 800, 1400 })
        {
            await HistoryGlobalReplayViewKit.LayOutAsync(view, width);
            Rect zoom = HistoryGlobalReplayViewKit.BoundsOf(view.ZoomGroups, view);

            if (view.ReplayStrip.ActualWidth == 0)
            {
                Assert.True(width < 700, $"At {width} the whole control has gone although a view this wide has room for Play.");
                continue;
            }

            Rect control = HistoryGlobalReplayViewKit.BoundsOf(view.ReplayControl, view);

            Assert.True(control.Right <= zoom.Left + pixel, $"At {width} the control overlaps the zoom group.");
            Assert.True(IsShown(view.ReplayPlayButton), $"At {width} Play is missing.");
            AssertWhole(view.ReplayPlayButton, width, pixel);
            AssertWhole(view.ReplayBar, width, pixel);
            AssertWhole(view.ReplaySpeed, width, pixel);
            AssertWhole(view.ReplayText, width, pixel);
        }
    });

    [Fact]
    public Task A_scaled_view_leaves_every_visual_made_later_at_the_default_dpi() => wpf.RunAsync(() =>
    {
        var scaled = new DrawingVisual();
        HistoryGlobalReplayViewKit.ApplyDpi(scaled, ScaledDpi);

        var fresh = new DrawingVisual();
        var freshView = new HistoryGlobalView();

        Assert.Equal(ScaledDpi, VisualTreeHelper.GetDpi(scaled).DpiScaleX);
        Assert.Equal(Dpi, VisualTreeHelper.GetDpi(fresh).DpiScaleX);
        Assert.Equal(Dpi, VisualTreeHelper.GetDpi(freshView).DpiScaleX);
    });

    [Fact]
    public void The_row_hides_the_text_then_shrinks_the_bar_to_its_minimum_then_drops_the_speed_then_the_bar()
    {
        const double play = 32;
        const double speed = 100;
        const double text = 120;
        const double bar = 200;
        const double minimum = 90;
        const double gap = 8;
        double full = play + gap + bar + gap + speed + gap + text;
        double withText = play + gap + gap + speed + gap + text;
        double withSpeed = play + gap + gap + speed;
        double withBar = play + gap;

        Assert.Equal((bar, true, true), Parts(HistoryGlobalReplayRow.Distribute(full, play, speed, text, bar, minimum, gap)));
        Assert.Equal((bar - 50, true, true), Parts(HistoryGlobalReplayRow.Distribute(full - 50, play, speed, text, bar, minimum, gap)));
        Assert.Equal((minimum, true, true), Parts(HistoryGlobalReplayRow.Distribute(withText + minimum, play, speed, text, bar, minimum, gap)));
        Assert.Equal((bar, false, true), Parts(HistoryGlobalReplayRow.Distribute(withText + minimum - 1, play, speed, text, bar, minimum, gap)));
        Assert.Equal((minimum, false, true), Parts(HistoryGlobalReplayRow.Distribute(withSpeed + minimum, play, speed, text, bar, minimum, gap)));
        Assert.Equal((gap + speed + minimum - 1, false, false), Parts(HistoryGlobalReplayRow.Distribute(withSpeed + minimum - 1, play, speed, text, bar, minimum, gap)));
        Assert.Equal((minimum, false, false), Parts(HistoryGlobalReplayRow.Distribute(withBar + minimum, play, speed, text, bar, minimum, gap)));
        Assert.Equal((0, false, false), Parts(HistoryGlobalReplayRow.Distribute(withBar + minimum - 1, play, speed, text, bar, minimum, gap)));
        Assert.Equal((0, false, false), Parts(HistoryGlobalReplayRow.Distribute(play, play, speed, text, bar, minimum, gap)));
    }

    private static (double Bar, bool Text, bool Speed) Parts(HistoryGlobalReplayRow.RowShare share)
    {
        return (share.Bar, share.ShowsText, share.ShowsSpeed);
    }

    private static bool IsShown(FrameworkElement element)
    {
        return LayoutInformation.GetLayoutSlot(element).Width > 0;
    }

    private static void AssertWhole(FrameworkElement element, double width, double pixel)
    {
        double slot = LayoutInformation.GetLayoutSlot(element).Width;

        Assert.True(slot == 0 || slot >= element.DesiredSize.Width - pixel, $"At {width} {element.GetType().Name} is clipped: slot {slot}, wants {element.DesiredSize.Width}.");
    }
}
