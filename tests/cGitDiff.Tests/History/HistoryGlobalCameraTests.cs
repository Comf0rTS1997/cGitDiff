using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

public sealed class HistoryGlobalCameraTests
{
    private const double Precision = 1e-9;
    private const double Width = 1200;
    private const double Height = 800;

    private static HistoryGlobalCamera NewCamera(HistoryGlobalBounds bounds)
    {
        var camera = new HistoryGlobalCamera();
        camera.SetViewport(Width, Height);
        camera.SetBounds(bounds);
        return camera;
    }

    [Fact]
    public void Zooming_around_a_point_keeps_the_world_point_under_the_pointer()
    {
        HistoryGlobalCamera camera = NewCamera(new HistoryGlobalBounds(-5000, 100, 0, 600));
        camera.CenterOn(-300, 120, 1);
        double worldX = camera.WorldX(420);
        double worldY = camera.WorldY(250);

        camera.ZoomBy(1.7, 420, 250);

        Assert.Equal(worldX, camera.WorldX(420), Precision);
        Assert.Equal(worldY, camera.WorldY(250), Precision);
        Assert.Equal(1.7, camera.Zoom, Precision);
    }

    [Fact]
    public void The_zoom_stays_between_25_and_300_percent_on_a_small_map()
    {
        HistoryGlobalCamera camera = NewCamera(new HistoryGlobalBounds(-400, 100, 0, 300));

        camera.ZoomAt(50, 0, 0);
        Assert.Equal(HistoryGlobalMetrics.ZoomMax, camera.Zoom);

        camera.ZoomAt(0.001, 0, 0);
        Assert.Equal(HistoryGlobalMetrics.ZoomMin, camera.Zoom);
    }

    [Fact]
    public void On_a_huge_map_the_user_can_zoom_out_as_far_as_the_fit_zoom_and_no_further()
    {
        HistoryGlobalCamera camera = NewCamera(new HistoryGlobalBounds(-2_700_000, 100, 0, 2600));

        camera.ZoomAt(0.0000001, 100, 100);

        Assert.Equal(camera.FitZoom, camera.Zoom, Precision);
        Assert.True(camera.FitZoom < HistoryGlobalMetrics.ZoomMin);
    }

    [Fact]
    public void Fit_shows_the_whole_map_in_the_middle_and_follows_the_window_size()
    {
        var bounds = new HistoryGlobalBounds(-1000, 200, 0, 400);
        HistoryGlobalCamera camera = NewCamera(bounds);

        camera.Fit();

        Assert.True(camera.IsFit);
        Assert.Equal(Width / bounds.Width, camera.Zoom, Precision);
        Assert.Equal(bounds.Left, camera.WorldLeft, Precision);
        Assert.Equal(bounds.Right, camera.WorldRight, Precision);

        camera.SetViewport(600, 800);

        Assert.True(camera.IsFit);
        Assert.Equal(600 / bounds.Width, camera.Zoom, Precision);
        Assert.Equal(bounds.Left, camera.WorldLeft, Precision);
    }

    [Fact]
    public void Panning_or_zooming_leaves_fit_mode()
    {
        HistoryGlobalCamera camera = NewCamera(new HistoryGlobalBounds(-1000, 200, 0, 400));
        camera.Fit();

        camera.PanBy(10, 0);

        Assert.False(camera.IsFit);
    }

    [Fact]
    public void Centering_puts_the_world_point_in_the_middle_of_the_window()
    {
        HistoryGlobalCamera camera = NewCamera(new HistoryGlobalBounds(-1000, 200, 0, 400));

        camera.CenterOn(-250, 118, 1);

        Assert.Equal(Width / 2, camera.ScreenX(-250), Precision);
        Assert.Equal(Height / 2, camera.ScreenY(118), Precision);
        Assert.Equal(1, camera.Zoom);
    }

    [Fact]
    public void A_zoom_step_multiplies_the_zoom_by_the_step_and_keeps_the_middle_fixed()
    {
        HistoryGlobalCamera camera = NewCamera(new HistoryGlobalBounds(-1000, 200, 0, 400));
        camera.CenterOn(-250, 118, 1);

        camera.ZoomStep(true);

        Assert.Equal(HistoryGlobalMetrics.ZoomStep, camera.Zoom, Precision);
        Assert.Equal(-250, camera.WorldX(Width / 2), Precision);

        camera.ZoomStep(false);

        Assert.Equal(1, camera.Zoom, Precision);
    }

    [Theory]
    [InlineData(3.0, HistoryGlobalLodMode.Labels, 1)]
    [InlineData(1.0, HistoryGlobalLodMode.Labels, 0)]
    [InlineData(0.55, HistoryGlobalLodMode.Labels, -1)]
    [InlineData(0.54, HistoryGlobalLodMode.Plain, -1)]
    [InlineData(0.25, HistoryGlobalLodMode.Plain, -2)]
    [InlineData(0.08, HistoryGlobalLodMode.Plain, -4)]
    [InlineData(0.079, HistoryGlobalLodMode.Overview, -4)]
    [InlineData(0.0007, HistoryGlobalLodMode.Overview, -11)]
    public void The_detail_level_follows_the_zoom_with_labels_from_55_percent_and_runs_below_8_percent(double zoom, HistoryGlobalLodMode mode, int octave)
    {
        HistoryGlobalLod lod = HistoryGlobalLod.For(zoom);

        Assert.Equal(mode, lod.Mode);
        Assert.Equal(octave, lod.Octave);
        Assert.InRange(zoom / lod.NominalZoom, 1, 2);
    }

    [Fact]
    public void A_chunk_covers_the_same_screen_width_at_the_nominal_zoom_of_every_level()
    {
        foreach (double zoom in new[] { 2.0, 0.6, 0.2, 0.01 })
        {
            HistoryGlobalLod lod = HistoryGlobalLod.For(zoom);

            Assert.Equal(HistoryGlobalMetrics.ChunkScreenPixels, lod.ChunkWorldWidth * lod.NominalZoom, Precision);
            (double left, double right) = lod.ChunkBounds(lod.ChunkIndexOf(-12345));
            Assert.InRange(-12345, left, right);
        }
    }
}
