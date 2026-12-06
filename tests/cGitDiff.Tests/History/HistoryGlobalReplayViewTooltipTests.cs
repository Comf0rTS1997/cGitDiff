using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.History;

/// <summary>Where the tooltip of a commit goes: the anchor it is given on the canvas, the corner it takes inside the map, and the layer that draws it in the map's own visual tree.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalReplayViewTooltipTests
{
    private const double TooltipWidth = 300;
    private const double TooltipHeight = 110;
    private const double AreaWidth = 1100;
    private const double AreaHeight = 500;
    private const double ShortAreaHeight = 150;
    private const double NodeX = 600;
    private const double NodeTop = 300;
    private const double NodeBottom = 312;
    private const double NodeSize = NodeBottom - NodeTop;
    private const double FlipTop = 20;
    private const double FlipBottom = FlipTop + NodeSize;
    private const double Edge = 5;
    private const double Oversize = 40;
    private const double Half = 2;
    private const double Dpi = 1;
    private const double ScaledDpi = 1.25;
    private const double Tolerance = 1e-6;
    private const int RepoMinutes = 12;

    private readonly WpfAppFixture wpf;

    public HistoryGlobalReplayViewTooltipTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public void The_tooltip_sits_centred_above_its_node()
    {
        (double x, double y) = Place(NodeX, NodeTop, NodeBottom, AreaHeight);

        Assert.Equal(NodeX, x + (TooltipWidth / Half), Tolerance);
        Assert.True(y + TooltipHeight < NodeTop, $"The tooltip ends at {y + TooltipHeight}, not above the node at {NodeTop}.");
    }

    [Fact]
    public void The_tooltip_flips_below_its_node_near_the_top_edge()
    {
        (double x, double y) = Place(NodeX, FlipTop, FlipBottom, AreaHeight);

        Assert.Equal(NodeX, x + (TooltipWidth / Half), Tolerance);
        Assert.True(y > FlipBottom, $"The tooltip starts at {y}, not below the node at {FlipBottom}.");
    }

    [Fact]
    public void The_tooltip_is_pushed_back_against_the_left_right_and_bottom_edges()
    {
        (double left, _) = Place(Edge, NodeTop, NodeBottom, AreaHeight);
        (double right, _) = Place(AreaWidth - Edge, NodeTop, NodeBottom, AreaHeight);
        (_, double bottom) = Place(NodeX, FlipTop, FlipBottom, ShortAreaHeight);

        Assert.Equal(0, left, Tolerance);
        Assert.Equal(AreaWidth - TooltipWidth, right, Tolerance);
        Assert.Equal(ShortAreaHeight - TooltipHeight, bottom, Tolerance);
    }

    [Theory]
    [InlineData(Edge, NodeTop, NodeBottom, AreaHeight)]
    [InlineData(AreaWidth - Edge, NodeTop, NodeBottom, AreaHeight)]
    [InlineData(NodeX, FlipTop, FlipBottom, ShortAreaHeight)]
    [InlineData(AreaWidth - Edge, AreaHeight - Edge, AreaHeight - Edge + NodeSize, AreaHeight)]
    [InlineData(AreaWidth + Oversize, AreaHeight + Oversize, AreaHeight + Oversize + NodeSize, AreaHeight)]
    [InlineData(-Oversize, -Oversize, NodeSize - Oversize, AreaHeight)]
    public void The_corner_never_leaves_the_area(double nodeX, double nodeTop, double nodeBottom, double areaHeight)
    {
        (double x, double y) = Place(nodeX, nodeTop, nodeBottom, areaHeight);

        Assert.InRange(x, 0, AreaWidth - TooltipWidth);
        Assert.InRange(y, 0, areaHeight - TooltipHeight);
    }

    [Theory]
    [InlineData(NodeX, NodeTop, NodeBottom)]
    [InlineData(AreaWidth - Edge, AreaHeight - Edge, AreaHeight - Edge + NodeSize)]
    public void A_tooltip_larger_than_the_area_is_pinned_to_its_start(double nodeX, double nodeTop, double nodeBottom)
    {
        (double x, double y) = HistoryGlobalTooltipPlacement.Place(AreaWidth + Oversize, AreaHeight + Oversize, AreaWidth, AreaHeight, nodeX, nodeTop, nodeBottom);

        Assert.Equal(0, x, Tolerance);
        Assert.Equal(0, y, Tolerance);
    }

    [Fact]
    public Task The_layer_puts_its_tooltip_where_the_placement_says_and_follows_the_anchor() => wpf.RunAsync(() =>
    {
        var tooltip = new Border { Width = TooltipWidth, Height = TooltipHeight };
        var layer = new HistoryGlobalTooltipLayer();
        layer.Children.Add(tooltip);
        layer.Measure(new Size(AreaWidth, AreaHeight));
        layer.Arrange(new Rect(0, 0, AreaWidth, AreaHeight));

        foreach ((double nodeX, double nodeTop, double nodeBottom) in new[] { (NodeX, NodeTop, NodeBottom), (NodeX, FlipTop, FlipBottom), (AreaWidth - Edge, AreaHeight - Edge, AreaHeight - Edge + NodeSize) })
        {
            layer.AnchorX = nodeX;
            layer.AnchorTop = nodeTop;
            layer.AnchorBottom = nodeBottom;
            layer.UpdateLayout();

            (double x, double y) = Place(nodeX, nodeTop, nodeBottom, AreaHeight);
            Vector offset = VisualTreeHelper.GetOffset(tooltip);

            Assert.Equal(x, offset.X, Tolerance);
            Assert.Equal(y, offset.Y, Tolerance);
        }
    });

    [Fact]
    public Task The_layer_never_asks_for_more_room_than_its_cell_offers() => wpf.RunAsync(() =>
    {
        var layer = new HistoryGlobalTooltipLayer();
        layer.Children.Add(new Border { Width = AreaWidth + Oversize, Height = AreaHeight + Oversize });

        layer.Measure(new Size(AreaWidth, AreaHeight));
        Assert.Equal(new Size(AreaWidth, AreaHeight), layer.DesiredSize);

        layer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Assert.Equal(new Size(0, 0), layer.DesiredSize);
    });

    [Theory]
    [InlineData(Dpi)]
    [InlineData(ScaledDpi)]
    public Task The_view_draws_the_tooltip_over_the_map_in_its_own_visual_tree_where_input_passes_through_it(double dpi) => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(RepoMinutes);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        HistoryGlobalViewModel model = host.Model;
        HistoryGlobalView view = HistoryGlobalReplayViewKit.ViewAt(model, dpi);
        await HistoryGlobalReplayViewKit.LayOutAsync(view, AreaWidth);
        HistoryGlobalTooltipLayer layer = view.TooltipLayer;

        Assert.Equal(Visibility.Collapsed, layer.Visibility);
        Assert.Same(layer, view.Root.Children[^1]);
        Assert.False(layer.IsHitTestVisible);
        Assert.False(layer.Focusable);
        Assert.True(layer.ClipToBounds);

        model.ShowTooltip(new HistoryGlobalHit(HistoryGlobalHitKind.Node, model.Layout!.HeadRow, null));
        await HistoryGlobalReplayViewKit.LayOutAsync(view, AreaWidth);
        Border tooltip = Assert.IsType<Border>(Assert.Single(layer.Children));

        Assert.Equal(Visibility.Visible, layer.Visibility);
        Assert.Equal(HistoryGlobalReplayViewKit.BoundsOf(view.Map, view), HistoryGlobalReplayViewKit.BoundsOf(layer, view));
        Assert.True(tooltip.IsDescendantOf(view), "The tooltip should be drawn in the view's own visual tree.");
        Assert.False(tooltip.IsHitTestVisible, "The tooltip should let the mouse through to the map.");
        Assert.DoesNotContain(PopupsIn(view), popup => popup.Child is { } child && (child == tooltip || child.IsAncestorOf(tooltip)));
        AssertPlacedAtAnchor(view, tooltip, model);

        model.TooltipX = AreaWidth - Edge;
        model.TooltipY = HistoryGlobalReplayViewKit.ViewHeight - Edge;
        model.TooltipBottom = HistoryGlobalReplayViewKit.ViewHeight - Edge + NodeSize;
        await HistoryGlobalReplayViewKit.LayOutAsync(view, AreaWidth);
        AssertPlacedAtAnchor(view, tooltip, model);

        model.HideTooltip();
        await HistoryGlobalReplayViewKit.LayOutAsync(view, AreaWidth);
        Assert.Equal(Visibility.Collapsed, layer.Visibility);
    });

    [Fact]
    public Task The_hover_and_the_replay_tooltip_hang_on_the_node_position_on_the_canvas_under_any_camera() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(12);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        HistoryGlobalViewModel model = host.Model;
        int head = model.Layout!.HeadRow;

        foreach ((double zoom, double dx, double dy) in new[] { (0.5, 0.0, 0.0), (1.0, 137.0, -52.0), (2.5, -300.0, 90.0) })
        {
            model.Layout.TryGetPosition(head, out double x, out double y);
            model.Camera.CenterOn(x, y, zoom);
            model.Camera.PanBy(dx, dy);

            model.ShowTooltip(new HistoryGlobalHit(HistoryGlobalHitKind.Node, head, null));

            AssertAnchoredAt(model, x, y);
            model.HideTooltip();
        }

        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        time.ElapseFrames(2);
        HistoryGlobalReveal reveal = model.Reveal!.Value;
        model.Layout.TryGetPosition(reveal.Plan.RowAt(reveal.Count - 1), out double newestX, out double newestY);

        foreach ((double dx, double dy) in new[] { (0.0, 0.0), (180.0, 40.0), (-640.0, -75.0) })
        {
            model.MarkUserMoved();
            model.Camera.PanBy(dx, dy);

            AssertAnchoredAt(model, newestX, newestY);
        }
    });

    private static (double X, double Y) Place(double nodeX, double nodeTop, double nodeBottom, double areaHeight)
    {
        return HistoryGlobalTooltipPlacement.Place(TooltipWidth, TooltipHeight, AreaWidth, areaHeight, nodeX, nodeTop, nodeBottom);
    }

    // Layout rounding at a scaled DPI may move the tooltip by up to a device pixel from the exact corner.
    private static void AssertPlacedAtAnchor(HistoryGlobalView view, Border tooltip, HistoryGlobalViewModel model)
    {
        Rect area = HistoryGlobalReplayViewKit.BoundsOf(view.TooltipLayer, view);
        Rect bounds = HistoryGlobalReplayViewKit.BoundsOf(tooltip, view);
        double pixel = HistoryGlobalReplayViewKit.OnePixel(view);
        (double x, double y) = HistoryGlobalTooltipPlacement.Place(tooltip.DesiredSize.Width, tooltip.DesiredSize.Height, area.Width, area.Height, model.TooltipX, model.TooltipY, model.TooltipBottom);

        Assert.Equal(area.Left + x, bounds.Left, pixel);
        Assert.Equal(area.Top + y, bounds.Top, pixel);
        Assert.InRange(bounds.Right, area.Left, area.Right + pixel);
        Assert.InRange(bounds.Bottom, area.Top, area.Bottom + pixel);
    }

    private static IEnumerable<Popup> PopupsIn(DependencyObject root)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);

            if (child is Popup popup)
            {
                yield return popup;
            }

            foreach (Popup nested in PopupsIn(child))
            {
                yield return nested;
            }
        }
    }

    private static void AssertAnchoredAt(HistoryGlobalViewModel model, double worldX, double worldY)
    {
        double radius = HistoryGlobalLod.For(model.Camera.Zoom).NodeRadius * model.Camera.Zoom;
        double screenY = model.Camera.ScreenY(worldY);

        Assert.Equal(model.Camera.ScreenX(worldX), model.TooltipX, Tolerance);
        Assert.Equal(screenY - radius, model.TooltipY, Tolerance);
        Assert.Equal(screenY + radius, model.TooltipBottom, Tolerance);
    }
}
