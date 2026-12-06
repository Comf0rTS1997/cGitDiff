using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Support;

namespace cGitDiff.Tests.History;

/// <summary>The details of the Global map the demo specifies: tooltip placement, node shapes and the hover size.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalUiFidelityTests
{
    private const double TooltipWidth = 200;
    private const double TooltipHeight = 80;
    private const double AreaWidth = 1000;
    private const double AreaHeight = 600;
    private const double NodeRadius = 5;
    private const double Tolerance = 0.01;
    private const double Center = 10;
    private const double BesideSharpCorner = 0.1;
    private const double InsideRoundedCorner = 1;

    private readonly WpfAppFixture wpf;

    public HistoryGlobalUiFidelityTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public void The_tooltip_sits_centred_above_the_node_with_a_small_gap()
    {
        (double x, double y) = HistoryGlobalTooltipPlacement.Place(TooltipWidth, TooltipHeight, AreaWidth, AreaHeight, 500, 300, 310);

        Assert.Equal(400, x, Tolerance);
        Assert.Equal(300 - 9 - TooltipHeight, y, Tolerance);
    }

    [Fact]
    public void The_tooltip_flips_below_the_node_when_there_is_no_room_above()
    {
        (double x, double y) = HistoryGlobalTooltipPlacement.Place(TooltipWidth, TooltipHeight, AreaWidth, AreaHeight, 500, 60, 70);

        Assert.Equal(400, x, Tolerance);
        Assert.Equal(70 + 9, y, Tolerance);
    }

    [Fact]
    public void The_tooltip_stays_inside_the_area_sideways()
    {
        (double left, _) = HistoryGlobalTooltipPlacement.Place(TooltipWidth, TooltipHeight, AreaWidth, AreaHeight, 10, 300, 310);
        (double right, _) = HistoryGlobalTooltipPlacement.Place(TooltipWidth, TooltipHeight, AreaWidth, AreaHeight, AreaWidth - 10, 300, 310);

        Assert.Equal(0, left, Tolerance);
        Assert.Equal(AreaWidth - TooltipWidth, right, Tolerance);
    }

    [Fact]
    public void A_pill_reserves_room_for_an_icon_only_when_it_has_one()
    {
        var measurer = new HistoryGlobalEstimatedTextMeasurer();
        var local = new HistoryGlobalPill(HistoryGlobalPillKind.LocalBranch, "main", "main", "main");
        var tag = new HistoryGlobalPill(HistoryGlobalPillKind.Tag, "main", "main", "main");
        var synced = new HistoryGlobalPill(HistoryGlobalPillKind.CurrentBranch, "main", "main", "main") { SyncedRemote = "origin/main" };

        double plain = HistoryGlobalPillMetrics.WidthOf(local, measurer);

        Assert.Equal(plain + HistoryGlobalMetrics.PillIconWidth, HistoryGlobalPillMetrics.WidthOf(tag, measurer), Tolerance);
        Assert.Equal(plain + (2 * HistoryGlobalMetrics.PillIconWidth), HistoryGlobalPillMetrics.WidthOf(synced, measurer), Tolerance);
    }

    [Fact]
    public Task Every_pill_icon_is_drawn_inside_the_16_unit_grid() => wpf.RunAsync(() =>
    {
        foreach (HistoryGlobalPillIcon icon in Enum.GetValues<HistoryGlobalPillIcon>().Where(candidate => candidate != HistoryGlobalPillIcon.None))
        {
            Geometry? art = HistoryGlobalPillArt.Of(icon);

            Assert.NotNull(art);
            Assert.True(new Rect(0, 0, HistoryGlobalPillArt.GridSize, HistoryGlobalPillArt.GridSize).Contains(art.Bounds), $"{icon} leaves the grid.");
        }
    });

    [Fact]
    public Task The_pill_text_takes_its_face_from_the_theme_font_resource() => wpf.RunAsync(() =>
    {
        object? saved = Application.Current.Resources["FontFamily"];
        Application.Current.Resources["FontFamily"] = new FontFamily("Consolas");

        try
        {
            var text = new HistoryGlobalGlyphText(11);

            Assert.Equal("Consolas", text.TextFaceName);
        }
        finally
        {
            Application.Current.Resources["FontFamily"] = saved;
        }
    });

    [Fact]
    public Task A_stash_node_is_a_rounded_square_and_the_hover_draws_a_node_one_third_larger() => wpf.RunAsync(() =>
    {
        var renderer = new HistoryGlobalChunkRenderer(HistoryGlobalTestPalette.Create(), new HistoryGlobalGlyphText(11));
        HistoryGlobalLod lod = HistoryGlobalLod.For(1);

        DrawingVisual stash = Draw(renderer, HistoryGlobalNodeClass.Stash, NodeRadius, lod);
        DrawingVisual plain = Draw(renderer, HistoryGlobalNodeClass.Default, NodeRadius, lod);
        DrawingVisual hovered = Draw(renderer, HistoryGlobalNodeClass.Default, NodeRadius * 1.35, lod);

        // A rounded square of twice the radius: the point beside its sharp corner is outside it, the point just inside the corner is in, which a circle would miss.
        RecordedShape square = Assert.Single(DrawingRecording.Of(stash).Shapes);
        Assert.Equal(NodeRadius * 2, square.Bounds.Width, Tolerance);
        Assert.Equal(NodeRadius * 2, square.Bounds.Height, Tolerance);
        Assert.True(square.Contains(new Point(Center, Center)));
        Assert.False(square.Contains(new Point(square.Bounds.Left + BesideSharpCorner, square.Bounds.Top + BesideSharpCorner)));
        Assert.True(square.Contains(new Point(square.Bounds.Left + InsideRoundedCorner, square.Bounds.Top + InsideRoundedCorner)));

        // A plain node is a circle, so the point beside the corner of its bounds is outside it too.
        RecordedShape circle = Assert.Single(DrawingRecording.Of(plain).Shapes);
        Assert.True(circle.Contains(new Point(Center, Center)));
        Assert.False(circle.Contains(new Point(circle.Bounds.Left + BesideSharpCorner, circle.Bounds.Top + BesideSharpCorner)));
        Assert.True(VisualTreeHelper.GetContentBounds(hovered).Width > VisualTreeHelper.GetContentBounds(plain).Width * 1.25);
    });

    private static DrawingVisual Draw(HistoryGlobalChunkRenderer renderer, HistoryGlobalNodeClass nodeClass, double radius, HistoryGlobalLod lod)
    {
        var visual = new DrawingVisual();

        using (DrawingContext context = visual.RenderOpen())
        {
            renderer.DrawNode(context, nodeClass, false, Center, Center, radius, lod);
        }

        return visual;
    }
}
