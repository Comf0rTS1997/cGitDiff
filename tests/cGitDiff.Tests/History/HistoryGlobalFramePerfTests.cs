using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Tests.Support;
using Xunit.Abstractions;

namespace cGitDiff.Tests.History;

/// <summary>P3c: building the drawing of the chunks that one pan or zoom step brings into view, off-screen, on the 100k repository.</summary>
[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class HistoryGlobalFramePerfTests
{
    private const double ViewportWidth = 1920;
    private const double ViewportHeight = 1080;
    private const double Dpi = 1;
    private const int PanSteps = 90;
    private const int ColdSteps = 14;
    private const int RasterFrames = 12;
    private const double RasterPanPixels = 300;
    private const double PanShare = 0.37;
    private static readonly TimeSpan MedianLimit = TimeSpan.FromMilliseconds(16);
    private static readonly TimeSpan WorstLimit = TimeSpan.FromMilliseconds(33);

    private readonly HugeRepoFixture huge;
    private readonly ITestOutputHelper output;

    public HistoryGlobalFramePerfTests(HugeRepoFixture huge, ITestOutputHelper output)
    {
        this.huge = huge;
        this.output = output;
    }

    [Fact]
    public async Task P3c_a_pan_or_zoom_step_builds_its_chunks_within_16_ms_median_and_33_ms_worst_at_every_zoom_level()
    {
        RepoContext repo = await huge.OpenAsync();
        (HistoryGlobalLayout layout, _) = await HistoryGlobalTestKit.LoadWithRefsAsync(repo, GitTestContext.Shared);
        HistoryGlobalBounds bounds = layout.GetBounds();
        double fit = Math.Min(ViewportWidth / bounds.Width, ViewportHeight / bounds.Height);
        var results = new List<string>();

        RunOnStaThread(() =>
        {
            foreach (double zoom in new[] { 1.0, HistoryGlobalMetrics.LabelMinZoom, HistoryGlobalMetrics.ZoomMin, HistoryGlobalMetrics.OverviewBelowZoom, fit })
            {
                results.Add(MeasureZoom(layout, bounds, zoom));
            }
        });

        results.ForEach(output.WriteLine);
        Assert.DoesNotContain(results, line => line.Contains("FAIL", StringComparison.Ordinal));
    }

    private static string MeasureZoom(HistoryGlobalLayout layout, HistoryGlobalBounds bounds, double zoom)
    {
        HistoryGlobalFrameBuilder builder = NewBuilder();
        var camera = new HistoryGlobalCamera();
        camera.SetViewport(ViewportWidth, ViewportHeight);
        camera.SetBounds(bounds);
        List<TimeSpan> pan = MeasurePan(layout, bounds, camera, builder, zoom);
        List<TimeSpan> cold = MeasureCold(layout, bounds, camera, zoom);
        string verdict = Verdict(pan, cold);
        string raster = MeasureRaster(layout, camera, builder);
        return $"P3c zoom {zoom * 100:F3} %: pan steps median {Median(pan):F2} ms worst {Worst(pan):F2} ms ({pan.Count} steps); cold level builds median {Median(cold):F2} ms worst {Worst(cold):F2} ms ({cold.Count} builds); limits 16 / 33 ms {verdict}; {raster}";
    }

    // Only reported, never judged, so a session that draws nothing says so instead of printing a cost that was never paid.
    private static string MeasureRaster(HistoryGlobalLayout layout, HistoryGlobalCamera camera, HistoryGlobalFrameBuilder builder)
    {
        if (!PerfRasterProbe.Draws())
        {
            return "software raster not measured: WPF draws nothing in this session";
        }

        var samples = new List<TimeSpan>();
        var root = new ContainerVisual();

        for (int i = 0; i < RasterFrames; i++)
        {
            camera.PanBy(RasterPanPixels, 0);
            HistoryGlobalFrame frame = builder.Build(layout, camera, Dpi, false);
            root.Children.Clear();
            root.Transform = new MatrixTransform(camera.Zoom, 0, 0, camera.Zoom, camera.OffsetX, camera.OffsetY);

            foreach (DrawingVisual visual in frame.Visuals)
            {
                root.Children.Add(visual);
            }

            var bitmap = new RenderTargetBitmap((int)ViewportWidth, (int)ViewportHeight, 96, 96, PixelFormats.Pbgra32);
            long start = Stopwatch.GetTimestamp();
            bitmap.Render(root);
            samples.Add(Stopwatch.GetElapsedTime(start));
        }

        return $"software raster of 1920x1080 median {Median(samples):F2} ms worst {Worst(samples):F2} ms (not part of the limit)";
    }

    private static List<TimeSpan> MeasurePan(HistoryGlobalLayout layout, HistoryGlobalBounds bounds, HistoryGlobalCamera camera, HistoryGlobalFrameBuilder builder, double zoom)
    {
        camera.CenterOn(bounds.Right - (ViewportWidth / zoom / 2), bounds.Height / 2, zoom);
        builder.Build(layout, camera, Dpi, false);
        var samples = new List<TimeSpan>();
        double stepPixels = ViewportWidth * PanShare;
        double travel = Math.Min(PanSteps * stepPixels / zoom, bounds.Width - (ViewportWidth / zoom));
        double step = travel / PanSteps;

        for (int i = 0; i < PanSteps; i++)
        {
            camera.PanBy(step * zoom, 0);
            long start = Stopwatch.GetTimestamp();
            builder.Build(layout, camera, Dpi, false);
            samples.Add(Stopwatch.GetElapsedTime(start));
        }

        return samples;
    }

    private static List<TimeSpan> MeasureCold(HistoryGlobalLayout layout, HistoryGlobalBounds bounds, HistoryGlobalCamera camera, double zoom)
    {
        var samples = new List<TimeSpan>();
        double span = Math.Max(0, bounds.Width - (ViewportWidth / zoom));

        for (int i = 0; i < ColdSteps; i++)
        {
            HistoryGlobalFrameBuilder fresh = NewBuilder();
            double left = bounds.Right - (ViewportWidth / zoom) - (span * i / ColdSteps);
            camera.CenterOn(left + (ViewportWidth / zoom / 2), bounds.Height / 2, zoom);
            long start = Stopwatch.GetTimestamp();
            fresh.Build(layout, camera, Dpi, false);
            samples.Add(Stopwatch.GetElapsedTime(start));
        }

        return samples;
    }

    private static string Verdict(List<TimeSpan> pan, List<TimeSpan> cold)
    {
        bool ok = Median(pan) <= MedianLimit.TotalMilliseconds && Worst(pan) <= WorstLimit.TotalMilliseconds
            && Median(cold) <= MedianLimit.TotalMilliseconds && Worst(cold) <= WorstLimit.TotalMilliseconds;
        return ok ? "OK" : "FAIL";
    }

    private static double Median(List<TimeSpan> samples)
    {
        return samples.Order().ElementAt(samples.Count / 2).TotalMilliseconds;
    }

    private static double Worst(List<TimeSpan> samples)
    {
        return samples.Max().TotalMilliseconds;
    }

    private static HistoryGlobalFrameBuilder NewBuilder()
    {
        return new HistoryGlobalFrameBuilder(new HistoryGlobalChunkRenderer(HistoryGlobalTestPalette.Create(), new HistoryGlobalGlyphText()));
    }

    private static void RunOnStaThread(Action work)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                work();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            throw new InvalidOperationException("The frame build failed.", failure);
        }
    }
}
