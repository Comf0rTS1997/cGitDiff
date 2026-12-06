using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using cGitDiff.Stash;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Stash;

/// <summary>The cover over the rows of a stash while git works: when it shows, where it sits, and how it goes on success, failure, cancel, a second stash and the end of the window.</summary>
[Collection(WpfCollection.Name)]
public sealed class StashTossCoverTests : IDisposable
{
    private const double Tolerance = 0.01;
    private const double LimitSeconds = 4;
    private const double GitSeconds = 0.5;
    private const int Rows = 3;
    private const double MovedRowsTop = 300;
    private const int BytesPerPixel = 4;
    private const int GreenOffset = 1;
    private const int BlurFactor = 3;

    private readonly WpfAppFixture wpf;

    public StashTossCoverTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static bool IsIdle(StashTossOverlayHarness harness)
    {
        return harness.Overlay.ActiveFlights == 0 && harness.Overlay.ActiveWaits == 0;
    }

    // Steps frames until the overlay is idle, and says whether a flight was ever in it.
    private static bool PlayOut(StashTossOverlayHarness harness)
    {
        bool flew = false;
        harness.StepUntil(
            () =>
            {
                flew |= harness.Overlay.ActiveFlights > 0;
                return IsIdle(harness);
            },
            LimitSeconds);
        return flew;
    }

    private static Rect[] RowRects(StashTossOverlayHarness harness)
    {
        return [.. harness.Rows.Children.OfType<FrameworkElement>().Take(Rows).Select(row => row.TransformToVisual(harness.Overlay).TransformBounds(new Rect(0, 0, row.ActualWidth, row.ActualHeight)))];
    }

    private static void AssertSameRect(Rect expected, Rect actual)
    {
        Assert.Equal(expected.Left, actual.Left, Tolerance);
        Assert.Equal(expected.Top, actual.Top, Tolerance);
        Assert.Equal(expected.Width, actual.Width, Tolerance);
        Assert.Equal(expected.Height, actual.Height, Tolerance);
    }

    // The largest change of brightness between two neighbouring pixels of one line of a picture.
    private static int SharpestStep(BitmapSource picture, int line)
    {
        var converted = new FormatConvertedBitmap(picture, PixelFormats.Pbgra32, null, 0);
        int stride = converted.PixelWidth * BytesPerPixel;
        var pixels = new byte[stride];
        converted.CopyPixels(new Int32Rect(0, line, converted.PixelWidth, 1), pixels, stride, 0);
        int sharpest = 0;

        for (int index = BytesPerPixel; index < pixels.Length; index += BytesPerPixel)
        {
            sharpest = Math.Max(sharpest, Math.Abs(pixels[index + GreenOffset] - pixels[index - BytesPerPixel + GreenOffset]));
        }

        return sharpest;
    }

    [Fact]
    public Task While_git_works_a_cover_shows_after_the_named_delay_exactly_over_the_rows_with_the_ring_in_its_middle() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(Rows);
        harness.Begin(StashTossScope.All);

        harness.Step(StashTossMotion.CoverDelaySeconds - (2 * StashTossOverlayHarness.Frame));

        Assert.Empty(harness.Covers());

        harness.Step(4 * StashTossOverlayHarness.Frame);
        StashTossCover cover = Assert.Single(harness.Covers());
        Rect rows = harness.RowsRect(Rows);
        var picture = (BitmapSource)cover.Backdrop.Source;
        var ring = cover.Ring;
        var ringCenter = new Point(Canvas.GetLeft(ring) + (ring.Width / 2), Canvas.GetTop(ring) + (ring.Height / 2));

        AssertSameRect(rows, new Rect(Canvas.GetLeft(cover), Canvas.GetTop(cover), cover.Width, cover.Height));
        AssertSameRect(new Rect(0, 0, rows.Width, rows.Height), cover.Clip.Bounds);
        Assert.Equal(rows.Width / 2, ringCenter.X, Tolerance);
        Assert.Equal(rows.Height / 2, ringCenter.Y, Tolerance);
        Assert.True(ring.IsIndeterminate);
        Assert.Equal(rows.Width, picture.PixelWidth, 1);
        Assert.Equal(rows.Height, picture.PixelHeight, 1);
        Assert.True(Panel.GetZIndex(cover) > 0, "The cover sits above every flight.");
        Assert.Equal(0, harness.Overlay.ActiveFlights);
        Assert.Empty(harness.Bin.Calls);

        harness.Step(StashTossMotion.CoverFadeInSeconds + StashTossOverlayHarness.Frame);

        Assert.Equal(1, cover.Opacity, Tolerance);
    });

    [Fact]
    public Task A_stash_that_works_within_the_named_delay_never_shows_a_cover_and_its_toss_starts_at_once() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(Rows);
        StashTossFlight flight = harness.Begin(StashTossScope.All);
        harness.Step(StashTossMotion.CoverDelaySeconds - (3 * StashTossOverlayHarness.Frame));

        flight.Succeed();
        harness.Step(StashTossOverlayHarness.Frame);

        Assert.Equal(1, harness.Overlay.ActiveFlights);

        bool covered = false;
        harness.StepUntil(
            () =>
            {
                covered |= harness.Covers().Count > 0;
                return IsIdle(harness);
            },
            LimitSeconds);

        Assert.False(covered, "A quick stash flickered a cover.");
        Assert.Equal(["open", "close+shake"], harness.Bin.Calls);
    });

    [Fact]
    public Task When_the_stash_works_the_cover_fades_out_over_the_rows_crumpling_from_where_they_were_when_it_started() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(Rows);
        Rect[] atStart = RowRects(harness);
        StashTossFlight flight = harness.Begin(StashTossScope.All);
        harness.Step(GitSeconds);
        StashTossCover cover = Assert.Single(harness.Covers());

        // The list moves its rows away as soon as git is done, before the toss has drawn a frame.
        harness.Rows.Margin = new Thickness(StashTossOverlayHarness.RowsLeft, MovedRowsTop, 0, 0);
        harness.Root.UpdateLayout();
        flight.Succeed();
        harness.Step(StashTossOverlayHarness.Frame);
        StashTossFlightView view = Assert.Single(harness.Overlay.Flights);

        for (int index = 0; index < Rows; index++)
        {
            AssertSameRect(atStart[index], view.Tiles[index].Bounds);
        }

        Assert.Same(cover, Assert.Single(harness.Covers()));
        Assert.True(Panel.GetZIndex(cover) > Panel.GetZIndex(view.Root), "The cover fades out above the crumpling rows.");

        double before = cover.Opacity;
        harness.Step(StashTossOverlayHarness.Frame);

        Assert.True(cover.Opacity < before, "The cover fades out once the stash is done.");

        harness.StepUntil(() => harness.Covers().Count == 0, LimitSeconds);

        Assert.Equal(1, harness.Overlay.ActiveFlights);
        Assert.Null(VisualTreeHelper.GetParent(cover));

        PlayOut(harness);

        Assert.Equal(["open", "close+shake"], harness.Bin.Calls);
        Assert.Empty(harness.Overlay.Children);
        Assert.False(harness.Frames.IsRunning);
    });

    [Fact]
    public Task A_failed_stash_fades_the_cover_out_and_tosses_nothing() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(Rows);
        StashTossFlight flight = harness.Begin(StashTossScope.All);
        harness.Step(GitSeconds);
        StashTossCover cover = Assert.Single(harness.Covers());

        flight.Fail();
        harness.Step(StashTossOverlayHarness.Frame);

        Assert.InRange(cover.Opacity, Tolerance, 1 - Tolerance);
        Assert.False(PlayOut(harness), "A failed stash tossed a ball.");
        Assert.Empty(harness.Bin.Calls);
        Assert.Empty(harness.Overlay.Children);
        Assert.False(harness.Frames.IsRunning);
        Assert.Null(VisualTreeHelper.GetParent(cover));
        Assert.Equal(0, harness.Toss.AirborneCount);
        Assert.True(flight.IsDone);
    });

    [Fact]
    public Task A_git_error_fades_the_cover_out_tosses_nothing_and_shows_the_error_as_before() => wpf.RunAsync(async () =>
    {
        var harness = new StashTossOverlayHarness(Rows);
        var gated = new StashTossGatedStashService();
        using var kit = new StashTossTestKit(gated, harness.Toss);

        Task stashing = kit.Operations.StashAllAsync();
        await gated.WaitForPushesAsync(1);
        harness.Step(GitSeconds);

        Assert.Single(harness.Covers());

        gated.Break(_ => true);
        await stashing;

        Assert.Equal(StashTossOutcome.Failed, Assert.Single(kit.Flights).Outcome);
        Assert.Single(kit.Host.Dialogs.Errors);
        Assert.False(PlayOut(harness), "A failed stash tossed a ball.");
        Assert.Empty(harness.Bin.Calls);
        Assert.Empty(harness.Overlay.Children);
    });

    [Fact]
    public Task Cancelling_a_running_stash_from_the_status_bar_removes_the_cover_and_tosses_nothing() => wpf.RunAsync(async () =>
    {
        var harness = new StashTossOverlayHarness(Rows);
        var gated = new StashTossGatedStashService();
        using var kit = new StashTossTestKit(gated, harness.Toss);

        Task stashing = kit.Operations.StashAllAsync();
        await gated.WaitForPushesAsync(1);
        harness.Step(GitSeconds);

        Assert.Single(harness.Covers());

        kit.Host.Runner.Current!.CancelCommand.Execute(null);
        await stashing;

        StashTossFlight flight = Assert.Single(kit.Flights);
        Assert.Equal(StashTossOutcome.Failed, flight.Outcome);
        Assert.True(flight.IsDone);
        Assert.Contains(kit.Host.Toasts.Toasts, toast => toast.Text.Contains("cancelled", StringComparison.Ordinal));
        Assert.Empty(kit.Host.Dialogs.Errors);
        Assert.False(PlayOut(harness), "A cancelled stash tossed a ball.");
        Assert.Empty(harness.Bin.Calls);
        Assert.Equal(0, harness.Toss.AirborneCount);
        Assert.Empty(harness.Overlay.Children);
    });

    [Fact]
    public Task Closing_the_window_while_git_works_leaves_no_cover_no_frames_no_spin_and_no_lid_change() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(Rows);
        StashTossFlight flight = harness.Begin(StashTossScope.All);
        harness.Step(GitSeconds);
        StashTossCover cover = Assert.Single(harness.Covers());

        harness.Overlay.Detach();

        Assert.Equal(0, harness.Overlay.ActiveWaits);
        Assert.Equal(0, harness.Overlay.ActiveFlights);
        Assert.Empty(harness.Overlay.Children);
        Assert.False(harness.Frames.IsRunning);
        Assert.Null(VisualTreeHelper.GetParent(cover));
        Assert.Equal(0, harness.Toss.AirborneCount);
        Assert.True(flight.IsDone);

        flight.Succeed();
        harness.Step(1);

        Assert.Empty(harness.Overlay.Children);
        Assert.Empty(harness.Bin.Calls);
        Assert.Empty(harness.Faults.Reported);
    });

    [Fact]
    public Task A_second_stash_while_the_first_still_works_takes_its_place_and_leaves_nothing_of_the_first_behind() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(Rows);
        StashTossFlight first = harness.Begin(StashTossScope.All);
        harness.Step(GitSeconds);
        StashTossCover firstCover = Assert.Single(harness.Covers());

        StashTossFlight second = harness.Begin(StashTossScope.All);

        Assert.Same(second, Assert.Single(harness.Overlay.Waits).Flight);
        Assert.Empty(harness.Covers());
        Assert.Null(VisualTreeHelper.GetParent(firstCover));
        Assert.True(first.IsDone);

        harness.Step(GitSeconds);

        Assert.NotSame(firstCover, Assert.Single(harness.Covers()));

        first.Succeed();
        harness.Step(StashTossOverlayHarness.Frame);

        Assert.Equal(0, harness.Overlay.ActiveFlights);

        second.Succeed();
        harness.Step(StashTossOverlayHarness.Frame);

        Assert.Same(second, Assert.Single(harness.Overlay.Flights).Flight);

        PlayOut(harness);

        Assert.Equal(["open", "close+shake"], harness.Bin.Calls);
        Assert.Empty(harness.Overlay.Children);
        Assert.False(harness.Frames.IsRunning);
    });

    [Fact]
    public Task The_cover_is_tinted_by_the_theme_and_blurs_the_rows_it_hides() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(Rows);
        harness.Begin(StashTossScope.All);
        harness.Step(GitSeconds);
        StashTossCover cover = Assert.Single(harness.Covers());
        var row = (BitmapSource)harness.Overlay.Waits[0].Tiles[0].Picture.Source;
        var blurred = (BitmapSource)cover.Backdrop.Source;
        int middle = (int)(StashTossRowsPane.RowHeight / 2);

        Assert.Equal(((SolidColorBrush)Application.Current.FindResource("SmokeBrush")).Color, ((SolidColorBrush)cover.Tint.Fill).Color);
        Assert.Equal((double)Application.Current.FindResource("StashTossCoverTintOpacity"), cover.Tint.Opacity);
        Assert.InRange(cover.Tint.Opacity, Tolerance, 1 - Tolerance);
        Assert.True(SharpestStep(blurred, middle) * BlurFactor < SharpestStep(row, middle), "The text of the rows is still sharp under the cover.");
    });
}
