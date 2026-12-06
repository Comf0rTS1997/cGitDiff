using System.Windows;
using System.Windows.Media.Animation;
using cGitDiff.Stash;

namespace cGitDiff.Tests.Stash;

/// <summary>The maths of the toss: the ballistic arc, the timeline from crumple to landing or fall, and the folding of the rows, read without any window.</summary>
public sealed class StashTossMotionTests
{
    private const double Tolerance = 1e-6;
    private const double LooseTolerance = 1e-3;
    private const double Epsilon = 1e-9;
    private const double ApexTolerance = 1;
    private const double Frame = 1.0 / 60;
    private const double BallSize = 30;
    private static readonly Point Start = new(200, 300);
    private static readonly Rect Mouth = new(1000, 780, 8, 1);

    private static StashTossTrack Track()
    {
        return StashTossTrack.Between(Start, Mouth, BallSize, 0);
    }

    // Steps the timeline in frames until the time has passed, and gathers what happened on the way.
    private static StashTossStep Run(StashTossTimeline timeline, double seconds)
    {
        var steps = StashTossStep.None;

        for (double time = 0; time < seconds - Tolerance && !timeline.IsDone; time += Frame)
        {
            steps |= timeline.Advance(Frame);
        }

        return steps;
    }

    [Fact]
    public void An_arc_starts_at_the_start_and_reaches_the_end_after_its_duration()
    {
        var end = new Point(900, 700);
        var arc = StashTossArc.Between(Start, end, 0.7, 120);

        Assert.Equal(Start.X, arc.At(0).X, Tolerance);
        Assert.Equal(Start.Y, arc.At(0).Y, Tolerance);
        Assert.Equal(end.X, arc.At(0.7).X, Tolerance);
        Assert.Equal(end.Y, arc.At(0.7).Y, LooseTolerance);
    }

    [Fact]
    public void An_arc_runs_steadily_in_x_and_falls_with_gravity_in_y()
    {
        var arc = StashTossArc.Between(Start, new Point(900, 700), 0.7, 120);
        const double step = 0.05;

        for (double time = step; time + step <= 0.7; time += step)
        {
            double secondDifferenceY = arc.At(time + step).Y - (2 * arc.At(time).Y) + arc.At(time - step).Y;
            double firstDifferenceX = arc.At(time + step).X - arc.At(time).X;

            Assert.Equal(arc.Gravity * step * step, secondDifferenceY, LooseTolerance);
            Assert.Equal((900 - Start.X) * step / 0.7, firstDifferenceX, LooseTolerance);
        }
    }

    [Fact]
    public void An_arc_rises_by_the_given_rise_and_then_falls()
    {
        var arc = StashTossArc.Between(Start, new Point(900, 700), 0.7, 120);

        Assert.Equal(Start.Y - 120, arc.At(arc.ApexTime).Y, LooseTolerance);
        Assert.True(arc.At(arc.ApexTime - 0.01).Y > arc.At(arc.ApexTime).Y);
        Assert.True(arc.At(arc.ApexTime + 0.01).Y > arc.At(arc.ApexTime).Y);
        Assert.InRange(arc.ApexTime, 0.05, 0.6);
    }

    [Fact]
    public void An_arc_to_a_mouth_above_the_start_still_peaks_above_both_ends()
    {
        var end = new Point(900, 100);
        double distance = (end - Start).Length;
        double rise = StashTossMotion.RiseFor(distance, end.Y - Start.Y);
        var arc = StashTossArc.Between(Start, end, StashTossMotion.DurationFor(distance), rise);

        Assert.True(arc.At(arc.ApexTime).Y <= end.Y - StashTossMotion.ApexClearance + LooseTolerance);
        Assert.Equal(end.Y, arc.At(arc.Duration).Y, LooseTolerance);
    }

    [Theory]
    [InlineData(0, StashTossMotion.TossMinSeconds)]
    [InlineData(StashTossMotion.TossFullDistance, StashTossMotion.TossMaxSeconds)]
    [InlineData(StashTossMotion.TossFullDistance * 3, StashTossMotion.TossMaxSeconds)]
    public void The_toss_takes_between_the_named_minimum_and_maximum_by_distance(double distance, double expected)
    {
        Assert.Equal(expected, StashTossMotion.DurationFor(distance), Tolerance);
    }

    [Fact]
    public void A_longer_toss_takes_longer()
    {
        Assert.True(StashTossMotion.DurationFor(300) < StashTossMotion.DurationFor(900));
        Assert.InRange(StashTossMotion.DurationFor(900), StashTossMotion.TossMinSeconds, StashTossMotion.TossMaxSeconds);
    }

    [Fact]
    public void The_track_ends_one_radius_under_the_rim_so_the_ball_is_hidden_by_then()
    {
        StashTossTrack track = Track();

        Assert.Equal(Mouth.Left + (Mouth.Width / 2), track.End.X, Tolerance);
        Assert.Equal(Mouth.Top, track.End.Y - (BallSize * track.LandScale / 2), Tolerance);
        Assert.InRange(track.LandScale, StashTossMotion.MinLandScale, 1);
        Assert.InRange(BallSize * track.LandScale, 1, Mouth.Width);
    }

    [Fact]
    public void The_ball_crumples_for_the_named_time_and_takes_off_once_after_it()
    {
        var timeline = new StashTossTimeline(Track());

        Assert.Equal(StashTossStep.None, timeline.Advance(0.1));
        Assert.Equal(StashTossStep.None, timeline.Advance(0.1));
        Assert.Equal(StashTossStep.None, timeline.Advance(0.09));
        Assert.Equal(StashTossPhase.Crumpling, timeline.Phase);

        Assert.Equal(StashTossStep.TookOff, timeline.Advance(0.02));
        Assert.Equal(StashTossPhase.Flying, timeline.Phase);
        Assert.Equal(StashTossStep.None, timeline.Advance(Frame));
    }

    [Fact]
    public void The_toss_starts_exactly_where_the_crumple_ended()
    {
        StashTossTrack track = Track();
        var timeline = new StashTossTimeline(track);

        timeline.Advance(0.1);
        timeline.Advance(0.1);
        timeline.Advance(0.1 - Epsilon);
        StashTossFrame before = timeline.Frame;
        Assert.Equal(StashTossPhase.Crumpling, timeline.Phase);
        timeline.Advance(2 * Epsilon);
        StashTossFrame after = timeline.Frame;
        Assert.Equal(StashTossPhase.Flying, timeline.Phase);

        Assert.Equal(before.Center.X, after.Center.X, LooseTolerance);
        Assert.Equal(before.Center.Y, after.Center.Y, LooseTolerance);
        Assert.Equal(before.Scale, after.Scale, LooseTolerance);
        Assert.Equal(before.Angle, after.Angle, LooseTolerance);
        Assert.Equal(before.StretchY, after.StretchY, LooseTolerance);
        Assert.Equal(track.Start.X, after.Center.X, LooseTolerance);
    }

    [Fact]
    public void A_successful_ball_lands_in_the_named_toss_time_hidden_under_the_rim()
    {
        StashTossTrack track = Track();
        var timeline = new StashTossTimeline(track);
        var steps = StashTossStep.None;
        double flightSeconds = 0;

        while (!timeline.IsDone)
        {
            StashTossStep step = timeline.Advance(Frame);
            steps |= step;
            flightSeconds += timeline.Phase == StashTossPhase.Crumpling ? 0 : Frame;
        }

        Assert.Equal(StashTossStep.TookOff | StashTossStep.Landed, steps);
        Assert.InRange(flightSeconds, StashTossMotion.TossMinSeconds, StashTossMotion.TossMaxSeconds + Frame);
        Assert.Equal(track.End.Y, timeline.Frame.Center.Y, LooseTolerance);
        Assert.Equal(track.LandScale, timeline.Frame.Scale, LooseTolerance);
    }

    [Fact]
    public void The_ball_turns_gently_and_shrinks_all_the_way_down()
    {
        var timeline = new StashTossTimeline(Track());
        double angle = 0;
        double scale = 1;

        while (!timeline.IsDone)
        {
            timeline.Advance(Frame);
            StashTossFrame frame = timeline.Frame;

            if (timeline.Phase == StashTossPhase.Crumpling)
            {
                continue;
            }

            Assert.True(frame.Angle >= angle - Tolerance);
            Assert.True(frame.Scale <= scale + Tolerance);
            angle = frame.Angle;
            scale = frame.Scale;
        }

        Assert.InRange(angle, 1, StashTossMotion.SpinDegrees * 1.2);
    }

    [Fact]
    public void The_ball_keeps_its_full_size_until_it_nears_the_bin_and_only_then_shrinks_into_the_mouth()
    {
        StashTossTrack track = Track();
        var timeline = new StashTossTimeline(track);
        int fullSizeFrames = 0;
        int flightFrames = 0;
        double lastScale = 1;

        while (!timeline.IsDone)
        {
            timeline.Advance(Frame);

            if (timeline.Phase == StashTossPhase.Crumpling)
            {
                continue;
            }

            StashTossFrame frame = timeline.Frame;
            flightFrames++;
            fullSizeFrames += Math.Abs(frame.Scale - 1) < Tolerance ? 1 : 0;
            Assert.True(frame.Scale <= lastScale + Tolerance);
            lastScale = frame.Scale;
        }

        Assert.True(fullSizeFrames >= flightFrames * StashTossMotion.ShrinkStartFraction * 0.9, "The ball stays at its full size for the first part of the flight.");
        Assert.Equal(track.LandScale, lastScale, LooseTolerance);
    }

    [Fact]
    public void The_ball_flies_through_the_apex_without_a_hold_and_lands_in_the_named_time()
    {
        StashTossTrack track = Track();
        var timeline = new StashTossTimeline(track);
        Point? last = null;
        double apexY = track.Arc.At(track.Arc.ApexTime).Y;
        double highest = double.MaxValue;
        int frames = 0;

        while (!timeline.IsDone)
        {
            timeline.Advance(Frame);
            frames++;

            if (timeline.Phase != StashTossPhase.Flying)
            {
                continue;
            }

            Point center = timeline.Frame.Center;
            Assert.True(last is null || (center - last.Value).Length > Epsilon, "The ball stopped in the air.");
            highest = Math.Min(highest, center.Y);
            last = center;
        }

        Assert.Equal(apexY, highest, ApexTolerance);
        Assert.InRange(frames * Frame, StashTossMotion.CrumpleSeconds + StashTossMotion.TossMinSeconds, StashTossMotion.CrumpleSeconds + StashTossMotion.TossMaxSeconds + Frame);
    }

    [Fact]
    public void The_timeline_is_a_pure_function_of_the_time_since_its_stash_worked()
    {
        var byFrames = new StashTossTimeline(Track());
        var byChunks = new StashTossTimeline(Track());
        const double chunk = 0.05;
        const double total = 0.6;

        Run(byFrames, total);

        for (double time = 0; time < total - Tolerance; time += chunk)
        {
            byChunks.Advance(chunk);
        }

        Assert.Equal(byFrames.Elapsed, byChunks.Elapsed, LooseTolerance);
        Assert.Equal(byFrames.Phase, byChunks.Phase);
        Assert.Equal(byFrames.Frame.Center.X, byChunks.Frame.Center.X, LooseTolerance);
        Assert.Equal(byFrames.Frame.Center.Y, byChunks.Frame.Center.Y, LooseTolerance);
        Assert.Equal(byFrames.Frame.Scale, byChunks.Frame.Scale, LooseTolerance);
        Assert.Equal(byFrames.Frame.Angle, byChunks.Frame.Angle, LooseTolerance);
    }

    [Fact]
    public void A_flight_without_a_ball_opens_the_lid_at_once_and_lands_after_the_named_dwell()
    {
        var timeline = StashTossTimeline.WithoutBall();

        Assert.Equal(StashTossStep.TookOff, timeline.Advance(Frame));
        Assert.Equal(StashTossPhase.Dwelling, timeline.Phase);
        Assert.False(timeline.IsDone);

        Assert.Equal(StashTossStep.Landed, Run(timeline, 1));
        Assert.True(timeline.IsDone);
        Assert.False(timeline.HasBall);
        Assert.Equal(StashTossMotion.NoBallDwellSeconds, timeline.Elapsed, Tolerance);
    }

    [Fact]
    public void A_flight_without_a_ball_gives_the_lid_time_to_open_before_it_closes()
    {
        var timeline = StashTossTimeline.WithoutBall();

        StashTossStep steps = timeline.Advance(Frame);

        Assert.Equal(StashTossStep.TookOff, steps);
        Assert.False(timeline.IsDone);
        Assert.Equal(StashTossStep.Landed, Run(timeline, StashTossMotion.NoBallDwellSeconds));
    }

    [Fact]
    public void A_finished_timeline_reports_nothing_more()
    {
        var timeline = new StashTossTimeline(Track());
        Run(timeline, 3);

        Assert.True(timeline.IsDone);
        Assert.Equal(StashTossStep.None, timeline.Advance(Frame));
    }

    [Fact]
    public void A_stalled_frame_counts_as_one_short_frame()
    {
        var timeline = new StashTossTimeline(Track());

        timeline.Advance(5);

        Assert.Equal(StashTossPhase.Crumpling, timeline.Phase);
        Assert.Equal(StashTossMotion.MaxFrameSeconds, timeline.Frame.CrumpleSeconds, Tolerance);
    }

    [Fact]
    public void A_row_that_has_not_started_to_fold_is_where_it_was()
    {
        StashTossTilePose pose = StashTossMotion.TilePose(0, new Size(300, 30), new Point(150, 100), new Point(150, 140), BallSize, 0);

        Assert.Equal(0, pose.OffsetX, Tolerance);
        Assert.Equal(0, pose.OffsetY, Tolerance);
        Assert.Equal(1, pose.ScaleX, Tolerance);
        Assert.Equal(1, pose.ScaleY, Tolerance);
        Assert.Equal(0, pose.Angle, Tolerance);
        Assert.Equal(1, pose.Opacity, Tolerance);
        Assert.Equal(0, pose.PaperOpacity, Tolerance);
    }

    [Fact]
    public void A_folded_row_has_collapsed_into_the_ball_and_faded()
    {
        var size = new Size(300, 30);
        StashTossTilePose pose = StashTossMotion.TilePose(1, size, new Point(150, 100), new Point(80, 140), BallSize, 1);

        Assert.Equal(-70, pose.OffsetX, Tolerance);
        Assert.Equal(40, pose.OffsetY, Tolerance);
        Assert.Equal(BallSize * StashTossMotion.TileFillWidth, size.Width * pose.ScaleX, Tolerance);
        Assert.Equal(BallSize * StashTossMotion.TileFillHeight, size.Height * pose.ScaleY, Tolerance);
        Assert.Equal(0, pose.Opacity, Tolerance);
        Assert.Equal(1, pose.PaperOpacity, Tolerance);
        Assert.NotEqual(0, pose.Angle);
    }

    [Fact]
    public void Neighbouring_rows_turn_opposite_ways_with_small_angles()
    {
        var size = new Size(300, 30);
        var origin = new Point(150, 100);

        StashTossTilePose first = StashTossMotion.TilePose(0, size, origin, origin, BallSize, 1);
        StashTossTilePose second = StashTossMotion.TilePose(1, size, origin, origin, BallSize, 1);

        Assert.True(first.Angle * second.Angle < 0);
        Assert.InRange(Math.Abs(first.Angle), 1, 60);
        Assert.InRange(Math.Abs(second.Angle), 1, 60);
    }

    [Fact]
    public void Later_rows_fold_a_little_later_and_all_have_folded_when_the_crumple_ends()
    {
        const int rows = 8;
        double mid = StashTossMotion.CrumpleSeconds / 2;

        Assert.True(StashTossMotion.TileProgress(rows - 1, rows, mid) < StashTossMotion.TileProgress(0, rows, mid));

        for (int index = 0; index < rows; index++)
        {
            Assert.Equal(1, StashTossMotion.TileProgress(index, rows, StashTossMotion.CrumpleSeconds), Tolerance);
            Assert.Equal(0, StashTossMotion.TileProgress(index, rows, 0), Tolerance);
        }
    }

    [Fact]
    public void The_ball_forms_as_the_rows_fade()
    {
        Assert.Equal(0, StashTossMotion.FormProgress(0), Tolerance);
        Assert.Equal(1, StashTossMotion.FormProgress(StashTossMotion.CrumpleSeconds), Tolerance);
        Assert.Equal(0, StashTossMotion.SmoothStep(StashTossMotion.BallFadeStart, StashTossMotion.BallFadeEnd, 0), Tolerance);
        Assert.Equal(1, StashTossMotion.SmoothStep(StashTossMotion.BallFadeStart, StashTossMotion.BallFadeEnd, 1), Tolerance);
        Assert.True(StashTossMotion.BallFadeStart < StashTossMotion.TileFadeEnd);
    }

    [Fact]
    public void Every_easing_of_the_toss_is_a_named_frozen_ease()
    {
        Assert.True(StashTossMotion.CrumpleEase.IsFrozen);
        Assert.True(StashTossMotion.ShrinkEase.IsFrozen);
        Assert.True(StashTossMotion.FadeEase.IsFrozen);
        Assert.Equal(EasingMode.EaseInOut, StashTossMotion.CrumpleEase.EasingMode);
        Assert.True(StashTossMotion.CrumpleEase.Ease(0.25) < 0.25);
        Assert.Equal(0.5, StashTossMotion.CrumpleEase.Ease(0.5), Tolerance);
    }

    [Fact]
    public void The_crumple_takes_about_three_hundred_and_the_toss_six_to_eight_hundred_milliseconds()
    {
        Assert.InRange(StashTossMotion.CrumpleSeconds, 0.25, 0.35);
        Assert.InRange(StashTossMotion.TossMinSeconds, 0.6, 0.8);
        Assert.InRange(StashTossMotion.TossMaxSeconds, 0.6, 0.8);
        Assert.True(StashTossMotion.TossMinSeconds < StashTossMotion.TossMaxSeconds);
    }
}
