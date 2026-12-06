using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Themes;

namespace cGitDiff.Tests.Stash;

/// <summary>The overlay over laid-out views: the flight from the rows to the bin once the stash worked, the lid that follows it, failure, concurrency, reduced motion and the end of the window.</summary>
[Collection(WpfCollection.Name)]
public sealed class StashTossOverlayTests : IDisposable
{
    private const double Tolerance = 0.01;
    private const double LimitSeconds = 4;
    private const int MeasuredFrames = 90;
    private const double FrameBudgetMilliseconds = 4;
    private const double NearRowsLeftMargin = 600;
    private const double GitSeconds = 2;
    private const int MaxFrames = 600;

    private readonly WpfAppFixture wpf;

    public StashTossOverlayTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static void FlyUntilAirborne(StashTossOverlayHarness harness)
    {
        harness.StepUntil(() => harness.Toss.AirborneCount > 0, LimitSeconds);
    }

    private static bool IsIdle(StashTossOverlayHarness harness)
    {
        return harness.Overlay.ActiveFlights == 0 && harness.Overlay.ActiveWaits == 0;
    }

    [Fact]
    public Task The_rows_crumple_into_a_ball_that_is_tossed_into_the_bin_only_once_the_stash_worked_and_the_lid_follows() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);

        StashTossFlight flight = harness.Begin(StashTossScope.All);

        Assert.Equal(1, harness.Overlay.ActiveWaits);
        Assert.Equal(3, harness.Overlay.Waits[0].Tiles.Count);
        Assert.All(harness.Overlay.Waits[0].Tiles, tile => Assert.Equal(0, tile.Paper.Opacity));
        Assert.True(harness.Frames.IsRunning);

        harness.Step(GitSeconds);

        Assert.Equal(0, harness.Overlay.ActiveFlights);
        Assert.Empty(harness.Bin.Calls);
        Assert.Equal(0, harness.Toss.AirborneCount);

        flight.Succeed();
        harness.Step(StashTossOverlayHarness.Frame);

        Assert.Equal(1, harness.Overlay.ActiveFlights);
        Assert.Equal(3, harness.Overlay.Flights[0].Tiles.Count);

        harness.Step(StashTossMotion.CrumpleSeconds + 0.05);

        Assert.Equal(["open"], harness.Bin.Calls);
        Assert.Equal(1, harness.Toss.AirborneCount);

        harness.StepUntil(() => IsIdle(harness), LimitSeconds);

        Assert.Equal(["open", "close+shake"], harness.Bin.Calls);
        Assert.Empty(harness.Overlay.Children);
        Assert.False(harness.Frames.IsRunning);
        Assert.Equal(0, harness.Toss.AirborneCount);
        Assert.True(flight.IsDone);
    });

    [Fact]
    public Task The_overlay_never_takes_a_click_or_the_focus() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        StashTossFlight flight = harness.Begin(StashTossScope.All);
        harness.Step(GitSeconds);
        StashTossCover cover = Assert.Single(harness.Covers());
        Point overRow = harness.Overlay.Waits[0].Tiles[0].Center;
        HitTestResult? hitOnCover = VisualTreeHelper.HitTest(harness.Root, overRow);

        flight.Succeed();
        harness.Step(StashTossOverlayHarness.Frame);
        StashTossFlightView view = harness.Overlay.Flights[0];
        HitTestResult? hit = VisualTreeHelper.HitTest(harness.Root, overRow);
        harness.Step(0.5);
        Point overBall = view.Timeline.Frame.Center;
        HitTestResult? hitOnBall = VisualTreeHelper.HitTest(harness.Root, overBall);

        Assert.False(harness.Overlay.IsHitTestVisible);
        Assert.False(harness.Overlay.Focusable);
        Assert.False(cover.IsHitTestVisible);
        Assert.False(cover.Focusable);
        Assert.False(view.Root.IsHitTestVisible);
        Assert.NotNull(hitOnCover);
        Assert.True(((Visual)hitOnCover.VisualHit).IsDescendantOf(harness.Rows), "The click reaches the row under the cover.");
        Assert.NotNull(hit);
        Assert.True(((Visual)hit.VisualHit).IsDescendantOf(harness.Rows), "The click reaches the row under the overlay.");
        Assert.True(hitOnBall is null || !((Visual)hitOnBall.VisualHit).IsDescendantOf(harness.Overlay), "The ball is not under the pointer.");
        Assert.IsType<StashTossOverlay>(harness.Root.Children[^1]);
    });

    [Fact]
    public Task A_stash_that_fails_tosses_nothing_and_leaves_the_lid_alone() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        StashTossFlight flight = harness.Begin(StashTossScope.All);
        harness.Step(0.1);

        flight.Fail();
        harness.StepUntil(() => IsIdle(harness), LimitSeconds);

        Assert.Empty(harness.Bin.Calls);
        Assert.Empty(harness.Overlay.Children);
        Assert.False(harness.Frames.IsRunning);
        Assert.True(flight.IsDone);
    });

    [Fact]
    public Task The_toss_starts_only_once_the_stash_worked_and_flies_through_the_apex_without_a_hold() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        StashTossFlight flight = harness.Begin(StashTossScope.All);

        harness.Step(3);

        Assert.Equal(0, harness.Overlay.ActiveFlights);
        Assert.Empty(harness.Bin.Calls);

        flight.Succeed();
        harness.Step(StashTossOverlayHarness.Frame);
        StashTossFlightView view = Assert.Single(harness.Overlay.Flights);
        Point? last = null;
        int frames = 0;

        for (; frames < MaxFrames && harness.Overlay.ActiveFlights > 0; frames++)
        {
            harness.Frames.Step(StashTossOverlayHarness.Frame);

            if (view.Timeline.Phase != StashTossPhase.Flying)
            {
                continue;
            }

            Point center = view.Timeline.Frame.Center;
            Assert.True(last is null || (center - last.Value).Length > Tolerance, "The ball hung in the air.");
            last = center;
        }

        Assert.InRange(frames * StashTossOverlayHarness.Frame, 0, StashTossMotion.CrumpleSeconds + StashTossMotion.TossMaxSeconds + (2 * StashTossOverlayHarness.Frame));
        Assert.Equal(["open", "close+shake"], harness.Bin.Calls);
    });

    [Fact]
    public Task Two_quick_stashes_each_get_a_ball_and_the_lid_stays_open_until_the_last_lands() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        StashTossFlight first = harness.Tossed(StashTossScope.All);
        harness.Step(0.15);
        StashTossFlight second = harness.Tossed(StashTossScope.All);

        Assert.Equal(2, harness.Overlay.ActiveFlights);

        harness.StepUntil(() => first.IsDone, LimitSeconds);

        Assert.False(second.IsDone);
        Assert.Equal(["open", "shake"], harness.Bin.Calls);
        Assert.Equal(1, harness.Toss.AirborneCount);

        harness.StepUntil(() => second.IsDone, LimitSeconds);

        Assert.Equal(["open", "shake", "close+shake"], harness.Bin.Calls);
        Assert.Equal(0, harness.Overlay.ActiveFlights);
        Assert.False(harness.Frames.IsRunning);
    });

    [Fact]
    public Task Two_landings_two_hundred_milliseconds_apart_shake_once_each_and_close_the_lid_once() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        StashTossFlight first = harness.Tossed(StashTossScope.All);
        harness.Step(0.2);
        StashTossFlight second = harness.Tossed(StashTossScope.All);
        int steps = 0;
        int firstLanded = 0;

        for (; steps < 400 && !second.IsDone; steps++)
        {
            harness.Frames.Step(StashTossOverlayHarness.Frame);
            firstLanded = firstLanded == 0 && first.IsDone ? steps : firstLanded;
        }

        Assert.True(second.IsDone);
        Assert.InRange((steps - firstLanded) * StashTossOverlayHarness.Frame, 0.1, 0.3);
        Assert.Equal(["open", "shake", "close+shake"], harness.Bin.Calls);
    });

    [Fact]
    public Task Switching_animations_off_with_a_ball_in_the_air_lets_it_land_and_closes_the_lid() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        harness.Tossed(StashTossScope.All);
        FlyUntilAirborne(harness);

        MotionScope.SetAnimationsOn(harness.Overlay, false);
        harness.StepUntil(() => IsIdle(harness), LimitSeconds);

        Assert.Equal(["open", "close+shake"], harness.Bin.Calls);
        Assert.Empty(harness.Overlay.Children);
        Assert.Equal(0, harness.Toss.AirborneCount);
        Assert.False(harness.Frames.IsRunning);
    });

    [Fact]
    public Task A_failure_while_another_ball_flies_leaves_the_lid_open_for_it() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        harness.Tossed(StashTossScope.All);
        harness.Step(StashTossMotion.CrumpleSeconds + 0.05);
        StashTossFlight second = harness.Begin(StashTossScope.All);

        second.Fail();
        harness.Step(StashTossOverlayHarness.Frame);

        Assert.Equal(["open"], harness.Bin.Calls);
        Assert.Equal(1, harness.Overlay.ActiveFlights);

        harness.StepUntil(() => IsIdle(harness), LimitSeconds);

        Assert.Equal(["open", "close+shake"], harness.Bin.Calls);
    });

    [Fact]
    public Task Under_reduced_motion_the_cover_and_its_ring_still_show_while_git_works_and_nothing_flies() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        MotionScope.SetAnimationsOn(harness.Overlay, false);

        StashTossFlight flight = harness.Begin(StashTossScope.All);
        harness.Step(StashTossMotion.CoverDelaySeconds + (2 * StashTossOverlayHarness.Frame));
        StashTossCover cover = Assert.Single(harness.Covers());

        Assert.Equal(1, cover.Opacity);
        Assert.True(cover.Ring.IsIndeterminate);

        flight.Succeed();
        harness.Step(StashTossOverlayHarness.Frame);

        Assert.Equal(0, harness.Overlay.ActiveFlights);
        Assert.Equal(0, harness.Overlay.ActiveWaits);
        Assert.Empty(harness.Overlay.Children);
        Assert.Empty(harness.Bin.Calls);
        Assert.Equal(0, harness.Toss.AirborneCount);
        Assert.False(harness.Frames.IsRunning);
        Assert.True(flight.IsDone);
    });

    [Fact]
    public Task Under_reduced_motion_a_stash_with_no_row_in_sight_plays_nothing_at_all() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        harness.Rows.ShowsRows = false;
        MotionScope.SetAnimationsOn(harness.Overlay, false);

        StashTossFlight flight = harness.Begin(StashTossScope.All);
        flight.Succeed();
        harness.Step(1);

        Assert.Equal(0, harness.Overlay.ActiveWaits);
        Assert.Equal(0, harness.Frames.StartCount);
        Assert.Empty(harness.Overlay.Children);
        Assert.Empty(harness.Bin.Calls);
    });

    [Fact]
    public Task Without_a_visible_row_only_the_lid_opens_closes_and_shakes_once_the_stash_worked() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        harness.Rows.ShowsRows = false;

        StashTossFlight flight = harness.Begin(StashTossScope.All);

        Assert.Equal(1, harness.Overlay.ActiveWaits);
        Assert.Empty(harness.Overlay.Waits[0].Tiles);

        harness.Step(GitSeconds);

        Assert.Empty(harness.Covers());
        Assert.Empty(harness.Bin.Calls);

        flight.Succeed();
        harness.Step(StashTossOverlayHarness.Frame);

        Assert.Equal(1, harness.Overlay.ActiveFlights);
        Assert.Null(harness.Overlay.Flights[0].Ball);
        Assert.Empty(harness.Overlay.Flights[0].Tiles);
        Assert.Equal(["open"], harness.Bin.Calls);

        harness.StepUntil(() => IsIdle(harness), LimitSeconds);

        Assert.Equal(["open", "close+shake"], harness.Bin.Calls);
    });

    [Fact]
    public Task Without_a_visible_row_a_failed_stash_leaves_the_lid_alone() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        harness.Rows.ShowsRows = false;
        StashTossFlight flight = harness.Begin(StashTossScope.All);
        harness.Step(StashTossOverlayHarness.Frame);

        flight.Fail();
        harness.Step(StashTossOverlayHarness.Frame);

        Assert.Empty(harness.Bin.Calls);
        Assert.Equal(0, harness.Overlay.ActiveFlights);
        Assert.Equal(0, harness.Overlay.ActiveWaits);
    });

    [Fact]
    public Task A_row_that_cannot_be_photographed_still_gets_the_icon_animation_and_the_stash_is_not_disturbed() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        harness.Rows.Stray = new Border { Width = 10, Height = 10 };

        StashTossFlight flight = harness.Begin(StashTossScope.All);

        Assert.Empty(harness.Overlay.Waits[0].Tiles);

        harness.Step(StashTossOverlayHarness.Frame);
        flight.Succeed();
        harness.Step(StashTossOverlayHarness.Frame);

        Assert.Equal(1, harness.Overlay.ActiveFlights);
        Assert.Null(harness.Overlay.Flights[0].Ball);

        harness.StepUntil(() => IsIdle(harness), LimitSeconds);

        Assert.Equal(["open", "close+shake"], harness.Bin.Calls);
    });

    [Fact]
    public Task Closing_the_window_mid_flight_leaves_no_ball_no_frame_callback_and_no_subscription() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        StashTossFlight flight = harness.Tossed(StashTossScope.All);
        harness.Step(0.5);
        var callsBefore = harness.Bin.Calls.ToArray();

        harness.Overlay.Detach();

        Assert.False(harness.Overlay.IsAttached);
        Assert.Equal(0, harness.Overlay.ActiveFlights);
        Assert.Equal(0, harness.Overlay.ActiveWaits);
        Assert.Empty(harness.Overlay.Children);
        Assert.False(harness.Frames.IsRunning);
        Assert.Equal(0, harness.Toss.AirborneCount);
        Assert.True(flight.IsDone);

        int starts = harness.Frames.StartCount;
        harness.Begin(StashTossScope.All);
        harness.Step(1);
        harness.Overlay.Detach();

        Assert.Equal(starts, harness.Frames.StartCount);
        Assert.Empty(harness.Overlay.Children);
        Assert.Equal(callsBefore, harness.Bin.Calls.ToArray());
    });

    [Fact]
    public Task Switching_the_page_while_git_works_still_tosses_the_rows_and_leaves_nothing_behind() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        StashTossFlight flight = harness.Begin(StashTossScope.All);
        harness.Step(0.2);

        harness.Root.Children.Remove(harness.Rows);
        harness.Root.UpdateLayout();
        flight.Succeed();
        harness.Step(StashTossOverlayHarness.Frame);

        Assert.Equal(3, Assert.Single(harness.Overlay.Flights).Tiles.Count);

        harness.StepUntil(() => IsIdle(harness), LimitSeconds);

        Assert.Empty(harness.Overlay.Children);
        Assert.False(harness.Frames.IsRunning);
        Assert.Equal(["open", "close+shake"], harness.Bin.Calls);
    });

    [Fact]
    public Task Attaching_again_forgets_the_first_window_wiring() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        var other = new StashToss();

        harness.Overlay.Attach(other, harness.Frames);
        harness.Begin(StashTossScope.All);

        Assert.Equal(0, harness.Overlay.ActiveWaits);

        other.Begin(new StashTossRequest(StashTossScope.All, []));

        Assert.Equal(1, harness.Overlay.ActiveWaits);
    });

    [Fact]
    public Task A_whole_tree_stash_asks_for_at_most_the_named_number_of_rows() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(StashTossMotion.MaxRows + 5);

        harness.Begin(StashTossScope.All);

        Assert.Equal(StashTossMotion.MaxRows, harness.Rows.LastMaximum);
        Assert.Equal(StashTossScope.All, harness.Rows.LastRequest!.Scope);
        Assert.Equal(StashTossMotion.MaxRows, harness.Overlay.Waits[0].Tiles.Count);
    });

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    public Task The_flight_starts_at_the_source_rows_and_ends_at_the_mouth_of_the_bin_at_the_dpi(double dpiScale) => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3, dpiScale, 120);
        harness.Tossed(StashTossScope.All);
        StashTossFlightView view = harness.Overlay.Flights[0];
        StashTossTrack track = view.Timeline.Track!;
        Rect mouth = harness.Bin.MouthIn(harness.Overlay);
        Rect binBox = harness.Bin.TransformToVisual(harness.Overlay).TransformBounds(new Rect(0, 0, harness.Bin.ActualWidth, harness.Bin.ActualHeight));
        Rect rows = Rect.Empty;

        for (int index = 0; index < view.Tiles.Count; index++)
        {
            var row = (FrameworkElement)harness.Rows.Children[index];
            Rect expected = row.TransformToVisual(harness.Overlay).TransformBounds(new Rect(0, 0, row.ActualWidth, row.ActualHeight));
            Rect actual = view.Tiles[index].Bounds;
            rows.Union(expected);

            Assert.Equal(expected.Left, actual.Left, Tolerance);
            Assert.Equal(expected.Top, actual.Top, Tolerance);
            Assert.Equal(expected.Width, actual.Width, Tolerance);
            Assert.Equal(expected.Height, actual.Height, Tolerance);

            var picture = (BitmapSource)view.Tiles[index].Picture.Source;
            Assert.Equal(LayoutRounding.Round(harness.Root, actual.Width) * dpiScale, picture.PixelWidth, Tolerance);
            Assert.Equal(LayoutRounding.Round(harness.Root, actual.Height) * dpiScale, picture.PixelHeight, Tolerance);
            Assert.Equal(StashTossRowsPane.RowWidth * dpiScale, picture.PixelWidth, 1);
            Assert.Equal(StashTossRowsPane.DpiBase * dpiScale, picture.DpiX, Tolerance);
        }

        Assert.Equal(rows.Left + (rows.Width / 2), track.Start.X, Tolerance);
        Assert.Equal(rows.Top + (rows.Height / 2), track.Start.Y, Tolerance);
        Assert.Equal(mouth.Left + (mouth.Width / 2), track.End.X, Tolerance);
        Assert.Equal(mouth.Top, track.End.Y - (track.BallDiameter * track.LandScale / 2), Tolerance);
        Assert.True(binBox.Contains(mouth));
        Assert.Equal(mouth.Top, view.Root.Clip.Bounds.Bottom, Tolerance);
        Assert.Equal(harness.Overlay.ActualWidth, view.Root.Clip.Bounds.Width, Tolerance);
        Assert.Equal(0, view.Root.Clip.Bounds.Top, Tolerance);
    });

    [Fact]
    public Task A_row_that_is_partly_scrolled_out_is_photographed_and_placed_only_where_it_shows() => wpf.RunAsync(() =>
    {
        const double cutTop = 12;
        const double shownHeight = 18;
        var harness = new StashTossOverlayHarness(2);
        harness.Rows.Part = new Rect(0, cutTop, StashTossRowsPane.RowWidth, shownHeight);
        harness.Begin(StashTossScope.All);
        StashTossTile tile = harness.Overlay.Waits[0].Tiles[0];
        var row = (FrameworkElement)harness.Rows.Children[0];
        Rect rowRect = row.TransformToVisual(harness.Overlay).TransformBounds(new Rect(0, 0, row.ActualWidth, row.ActualHeight));

        Assert.Equal(rowRect.Top + cutTop, tile.Bounds.Top, Tolerance);
        Assert.Equal(shownHeight, tile.Bounds.Height, Tolerance);
        Assert.Equal(StashTossRowsPane.RowWidth, tile.Bounds.Width, Tolerance);
        Assert.Equal(shownHeight, ((BitmapSource)tile.Picture.Source).PixelHeight, 1);
    });

    [Fact]
    public Task The_ball_flies_a_parabola_that_stays_inside_the_window() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(1, 1, 60);
        harness.Tossed(StashTossScope.All);
        StashTossTrack track = harness.Overlay.Flights[0].Timeline.Track!;
        double radius = track.BallDiameter / 2;

        for (double time = 0; time <= track.Arc.Duration; time += StashTossOverlayHarness.Frame)
        {
            Point at = track.Arc.At(time);

            Assert.InRange(at.X, radius, StashTossOverlayHarness.Width - radius);
            Assert.True(at.Y - radius >= -Tolerance, "The ball leaves through the top of the window.");
        }

        Assert.True(track.Arc.At(track.Arc.ApexTime).Y < track.Start.Y, "The ball rises above its start.");
    });

    [Fact]
    public Task A_longer_toss_takes_a_longer_time_within_the_named_range() => wpf.RunAsync(() =>
    {
        var far = new StashTossOverlayHarness(2, 1, 120);
        far.Tossed(StashTossScope.All);
        var near = new StashTossOverlayHarness(2, 1, 120);
        near.Rows.Margin = new Thickness(NearRowsLeftMargin, 120, 0, 0);
        near.Root.UpdateLayout();
        near.Tossed(StashTossScope.All);

        double farSeconds = far.Overlay.Flights[0].Timeline.Track!.Arc.Duration;
        double nearSeconds = near.Overlay.Flights[0].Timeline.Track!.Arc.Duration;

        Assert.True(nearSeconds < farSeconds);
        Assert.InRange(nearSeconds, StashTossMotion.TossMinSeconds, StashTossMotion.TossMaxSeconds);
        Assert.InRange(farSeconds, StashTossMotion.TossMinSeconds, StashTossMotion.TossMaxSeconds);
    });

    [Fact]
    public Task The_ball_starts_the_toss_where_the_rows_folded_into_it_with_no_jump() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        harness.Tossed(StashTossScope.All);
        StashTossFlightView view = harness.Overlay.Flights[0];
        StashTossTrack track = view.Timeline.Track!;
        Point folded = track.Start;

        harness.StepUntil(() => view.Timeline.Phase != StashTossPhase.Crumpling, LimitSeconds);
        Point first = view.Timeline.Frame.Center;
        harness.Step(StashTossOverlayHarness.Frame);
        Point next = view.Timeline.Frame.Center;

        Assert.True((first - folded).Length < track.BallDiameter, "The toss takes off from the folded ball.");
        Assert.True((next - first).Length < track.BallDiameter, "A frame of the toss moves the ball by less than its own size.");
    });

    [Fact]
    public Task Stepping_a_flight_costs_a_frame_less_than_the_budget() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(StashTossMotion.MaxRows);
        harness.Tossed(StashTossScope.All);
        harness.StepUntil(() => IsIdle(harness), LimitSeconds);

        harness.Tossed(StashTossScope.All);
        var costs = new List<double>();

        for (int frame = 0; frame < MeasuredFrames; frame++)
        {
            long start = Stopwatch.GetTimestamp();
            harness.Frames.Step(StashTossOverlayHarness.Frame);
            costs.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        costs.Sort();
        double mean = costs.Average();
        double median = costs[costs.Count / 2];

        Assert.True(mean <= FrameBudgetMilliseconds, $"A frame took {mean:0.000} ms on average.");
        Assert.True(median <= FrameBudgetMilliseconds, $"A typical frame took {median:0.000} ms.");
    });
}
