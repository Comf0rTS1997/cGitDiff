using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Themes;

namespace cGitDiff.Tests.History;

[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalViewTests
{
    private const double LayoutWidth = 1200;
    private const double LayoutHeight = 800;
    private const double EmptyCorner = 10;
    private const double LegendGap = 10;
    private const double LegendDotSize = 10;
    private const string FocusRingThicknessKey = "HistoryGlobalFocusRingThickness";

    private readonly WpfAppFixture wpf;

    public HistoryGlobalViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task The_view_lays_out_without_a_model_and_without_a_binding_error() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        var view = new HistoryGlobalView();

        await LayOutAsync(view);

        Assert.NotNull(FindChild<HistoryGlobalCanvas>(view));
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_history_page_shows_the_global_view_with_its_search_header_and_hides_the_graph_list() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        host.Inner.Model.GlobalContent = host.Model;
        host.Inner.Model.ViewKind = HistoryViewKind.Global;
        var page = new HistoryPage { DataContext = host.Inner.Model };

        await LayOutAsync(page);

        Assert.False(host.Inner.Model.IsGraphShown);
        Assert.NotNull(FindChild<HistoryGlobalView>(page));
        Assert.NotNull(FindChild<HistoryGlobalCanvas>(page));
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_legend_is_one_compact_line_until_it_opens_then_the_card_grows_upward_to_the_names_at_the_same_width_and_shrinks_back() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        host.Model.Legend.Add(new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Default, "main", 120, " default · 120"));
        host.Model.Legend.Add(new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Current, "feature/long-name", 7, " current · 7 not in main"));
        host.Model.Legend.Add(new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Other, "Other branches", 33, " · 33"));
        host.Model.Legend.Add(new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Lost, "Unreachable", 2, " · 2 kept by the reflog"));
        var view = new HistoryGlobalView { DataContext = host.Model };
        await LayOutAsync(view);
        double closedWidth = view.Legend.ActualWidth;
        double closedHeight = view.Legend.ActualHeight;
        Assert.Equal(Visibility.Visible, view.LegendMini.Visibility);
        Assert.Equal(Visibility.Hidden, view.LegendFull.Visibility);

        view.IsLegendOpen = true;
        await LayOutAsync(view);

        Assert.Equal(Visibility.Hidden, view.LegendMini.Visibility);
        Assert.Equal(Visibility.Visible, view.LegendFull.Visibility);
        Assert.Equal(closedWidth, view.Legend.ActualWidth);
        Assert.True(view.Legend.ActualHeight > closedHeight, $"The open legend ({view.Legend.ActualHeight}) should be taller than the compact line ({closedHeight}).");

        view.IsLegendOpen = false;
        await LayOutAsync(view);

        Assert.Equal(closedWidth, view.Legend.ActualWidth);
        Assert.Equal(closedHeight, view.Legend.ActualHeight);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_legend_fades_and_grows_on_hover_and_on_keyboard_focus_and_moves_not_at_all_under_reduced_motion() => wpf.RunAsync(async () =>
    {
        var animated = new HistoryGlobalView();
        var still = new HistoryGlobalView();
        await LayOutAsync(animated);
        await LayOutAsync(still);

        MotionScope.SetAnimationsOn(still, false);

        var events = animated.Legend.Triggers.OfType<EventTrigger>().Select(trigger => trigger.RoutedEvent).ToList();
        Assert.Contains(UIElement.MouseEnterEvent, events);
        Assert.Contains(UIElement.MouseLeaveEvent, events);
        Assert.Contains(Keyboard.GotKeyboardFocusEvent, events);
        Assert.Contains(Keyboard.LostKeyboardFocusEvent, events);
        var grow = (Storyboard)animated.Resources["HistoryGlobalLegendGrow"];
        string[] grown = grow.Children.OfType<DoubleAnimation>().Select(animation => $"{Storyboard.GetTargetName(animation)}.{Storyboard.GetTargetProperty(animation).Path}").ToArray();
        Assert.Equal(["LegendFull.Opacity", "LegendScale.ScaleX", "LegendScale.ScaleY", "LegendRise.Y"], grown);
        Assert.Empty(still.Legend.Triggers);
        still.IsLegendOpen = true;
        await LayOutAsync(still);
        Assert.Equal(Visibility.Visible, still.LegendFull.Visibility);
    });

    [Fact]
    public Task The_legend_focus_ring_builds_the_way_keyboard_navigation_draws_it() => wpf.RunAsync(async () =>
    {
        var view = new HistoryGlobalView();
        await LayOutAsync(view);

        // Keyboard navigation draws a focus visual as a bare Control styled with the element's FocusVisualStyle.
        var focusVisual = new Control { Style = view.Legend.FocusVisualStyle };
        focusVisual.ApplyTemplate();
        focusVisual.Measure(new Size(LayoutWidth, LayoutHeight));

        var ring = Assert.IsType<Border>(VisualTreeHelper.GetChild(focusVisual, 0));
        Assert.Equal(view.FindResource(FocusRingThicknessKey), ring.BorderThickness);
    });

    [Fact]
    public Task The_canvas_draws_chunks_for_the_loaded_map_and_redraws_after_a_zoom() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        var view = new HistoryGlobalView { DataContext = host.Model };
        await LayOutAsync(view);
        await host.LoadAsync();
        var canvas = FindChild<HistoryGlobalCanvas>(view)!;
        canvas.RenderNow();
        int atFullZoom = canvas.ChunkCount;

        host.Model.FitAllCommand.Execute(null);
        canvas.RenderNow();

        Assert.True(atFullZoom > 0, "No chunk was drawn at 100 %.");
        Assert.True(canvas.ChunkCount > 0, "No chunk was drawn at fit.");
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task A_drag_pans_the_map_without_selecting_and_a_click_selects() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        var view = new HistoryGlobalView { DataContext = host.Model };
        await LayOutAsync(view);
        await host.LoadAsync();
        var canvas = FindChild<HistoryGlobalCanvas>(view)!;
        double before = host.Model.Camera.OffsetX;
        (double x, double y) = host.PositionOf(host.Model.Layout!.IdOf(host.Model.Layout.HeadRow));

        canvas.BeginPress(new Point(x, y), 1);
        canvas.MovePointer(new Point(x + 60, y + 10));
        canvas.EndPress(new Point(x + 60, y + 10), false);

        Assert.NotEqual(before, host.Model.Camera.OffsetX);
        Assert.Equal(HistoryGlobalViewModel.NoRow, host.Model.SelectedRow);

        (double sx, double sy) = host.PositionOf(host.Model.Layout.IdOf(host.Model.Layout.HeadRow));
        canvas.BeginPress(new Point(sx, sy), 1);
        canvas.EndPress(new Point(sx, sy), false);

        Assert.Equal(host.Model.Layout.HeadRow, host.Model.SelectedRow);
    });

    [Fact]
    public Task The_mouse_wheel_zooms_around_the_pointer_and_keeps_the_point_under_it() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        var view = new HistoryGlobalView { DataContext = host.Model };
        await LayOutAsync(view);
        await host.LoadAsync();
        var canvas = FindChild<HistoryGlobalCanvas>(view)!;
        var pointer = new Point(300, 200);
        double worldX = host.Model.Camera.WorldX(pointer.X);

        canvas.Wheel(pointer, 120);

        Assert.True(host.Model.Camera.Zoom > 1);
        Assert.Equal(worldX, host.Model.Camera.WorldX(pointer.X), 1e-6);
    });

    [Theory]
    [InlineData(0.0003)]
    [InlineData(0.05)]
    [InlineData(0.3)]
    [InlineData(1.0)]
    [InlineData(2.5)]
    public Task The_canvas_draws_at_every_level_of_detail_without_an_error(double zoom) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        var view = new HistoryGlobalView { DataContext = host.Model };
        await LayOutAsync(view);
        await host.LoadAsync();
        var canvas = FindChild<HistoryGlobalCanvas>(view)!;
        host.Model.Layout!.TryGetPosition(host.Model.Layout.HeadRow, out double x, out double y);

        host.Model.Camera.CenterOn(x, y, Math.Max(zoom, host.Model.Camera.MinZoom));
        canvas.RenderNow();

        Assert.True(canvas.ChunkCount > 0);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task The_map_shows_a_grab_hand_on_empty_ground_and_the_arrow_over_a_node() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        var view = new HistoryGlobalView { DataContext = host.Model };
        await LayOutAsync(view);
        await host.LoadAsync();
        var canvas = FindChild<HistoryGlobalCanvas>(view)!;
        (double x, double y) = host.PositionOf(host.Model.Layout!.IdOf(host.Model.Layout.HeadRow));

        canvas.MovePointer(new Point(x, y));
        Cursor overNode = canvas.Cursor;
        canvas.MovePointer(new Point(LayoutWidth - EmptyCorner, LayoutHeight - EmptyCorner));

        Assert.Equal(Cursors.Arrow, overNode);
        Assert.Equal(Cursors.Hand, canvas.Cursor);
    });

    [Fact]
    public Task The_compact_legend_spaces_its_items_by_ten_and_the_dashed_dots_are_shapes() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        var view = new HistoryGlobalView { DataContext = host.Model };
        host.Model.Legend.Add(new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Default, "main", 120, " default · 120"));
        host.Model.Legend.Add(new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Current, "feature", 7, " current · 7"));
        host.Model.Legend.Add(new HistoryGlobalLegendItem(HistoryGlobalLegendKind.Lost, "Unreachable", 2, " · 2 kept by the reflog"));
        await LayOutAsync(view);

        double[] gaps = Enumerable.Range(0, 3).Select(index => ((FrameworkElement)view.LegendMini.ItemContainerGenerator.ContainerFromIndex(index)).Margin.Left).ToArray();
        view.IsLegendOpen = true;
        await LayOutAsync(view);

        Assert.Equal([0, LegendGap, LegendGap], gaps);
        Assert.Equal(LegendDotSize, FindChild<ContentControl>(view.LegendMini)!.ActualWidth);
        Assert.Contains(FindAll<Shape>(view.LegendFull), shape => shape.StrokeDashArray.Count == 2 && shape.Visibility == Visibility.Visible);
    });

    [Fact]
    public Task The_zoom_groups_have_dividers_and_the_fit_button_takes_the_sel_colour_while_the_map_is_fitted() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        var view = new HistoryGlobalView { DataContext = host.Model };
        await LayOutAsync(view);
        await host.LoadAsync();
        var dividerStyle = (Style)view.FindResource("HistoryGlobalZoomDividerStyle");
        var sel = (SolidColorBrush)view.FindResource("SelBrush");
        host.Model.Camera.CenterOn(0, 0, 1);

        host.Model.FitAllCommand.Execute(null);
        await LayOutAsync(view);

        Assert.Equal(3, FindAll<Border>(view).Count(border => ReferenceEquals(border.Style, dividerStyle)));
        Assert.True(host.Model.IsFit);
        Assert.Equal(sel.Color, ((SolidColorBrush)view.FitButton.Background).Color);
    });

    [Fact]
    public Task The_refocus_button_draws_the_demo_crosshair_and_keeps_its_name() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        var view = new HistoryGlobalView { DataContext = host.Model };
        await LayOutAsync(view);

        Wpf.Ui.Controls.Button refocus = FindAll<Wpf.Ui.Controls.Button>(view).Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Re-focus");

        var icon = Assert.IsType<System.Windows.Shapes.Path>(refocus.Content);
        Assert.Same(view.FindResource("IconCrosshairGeometry"), icon.Data);
    });

    private static List<T> FindAll<T>(DependencyObject root)
        where T : DependencyObject
    {
        var found = new List<T>();

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
            {
                found.Add(match);
            }

            found.AddRange(FindAll<T>(child));
        }

        return found;
    }

    private static T? FindChild<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
            {
                return match;
            }

            T? deeper = FindChild<T>(child);

            if (deeper is not null)
            {
                return deeper;
            }
        }

        return null;
    }

    private static async Task LayOutAsync(UIElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }
}

/// <summary>The repository the view tests draw: a few branches, a stash and a lost commit.</summary>
public static class HistoryGlobalViewModelTestsRepo
{
    public static TempRepo Build()
    {
        TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "1", "root");
        repo.CommitFile("a.txt", "2", "main two");
        repo.Git("checkout", "-q", "-b", "feature");
        repo.CommitFile("b.txt", "1", "feature one");
        repo.CommitFile("b.txt", "2", "feature two");
        repo.Git("tag", "v1");
        repo.Write("b.txt", "stashed");
        repo.Git("stash", "push", "-m", "wip stash");
        return repo;
    }
}
