using System.Windows;
using cGitDiff.Changes;

namespace cGitDiff.Tests.Changes;

/// <summary>The geometry and timing of the slide: where a ghost goes, how it eases, when it fades and how long it takes.</summary>
public sealed class ChangesSlideMotionTests
{
    private const double Tolerance = 1e-9;
    private const double RowHeight = 28;
    private const double RowWidth = 300;
    private static readonly Rect Viewport = new(0, 40, RowWidth, 400);
    private static readonly Rect Source = new(0, 300, RowWidth, RowHeight);

    [Fact]
    public void The_slide_is_short_and_capped_to_a_few_rows()
    {
        Assert.InRange(ChangesSlideMotion.SlideSeconds, 0.2, 0.25);
        Assert.InRange(ChangesSlideMotion.MaxRows, 1, 12);
    }

    [Fact]
    public void A_row_in_sight_is_the_end_of_the_track_and_the_ghost_does_not_fade()
    {
        var landing = new Rect(0, 100, RowWidth, RowHeight);

        ChangesSlideTrack track = ChangesSlideTrack.Toward(Source, landing, Viewport, ChangesGroupKind.Staged);

        Assert.Equal(Source.TopLeft, track.Start);
        Assert.Equal(landing.TopLeft, track.End);
        Assert.False(track.FadesOut);
    }

    [Fact]
    public void A_row_partly_in_sight_counts_as_in_sight_and_one_that_only_touches_the_edge_does_not()
    {
        var partly = new Rect(0, Viewport.Top - (RowHeight / 2), RowWidth, RowHeight);
        var touching = new Rect(0, Viewport.Top - RowHeight, RowWidth, RowHeight);

        Assert.False(ChangesSlideTrack.Toward(Source, partly, Viewport, ChangesGroupKind.Staged).FadesOut);
        Assert.True(ChangesSlideTrack.Toward(Source, touching, Viewport, ChangesGroupKind.Staged).FadesOut);
    }

    [Fact]
    public void A_row_out_of_sight_sends_the_ghost_just_past_the_nearer_edge_and_fades_it()
    {
        var aboveRow = new Rect(0, -500, RowWidth, RowHeight);
        var belowRow = new Rect(0, 900, RowWidth, RowHeight);

        ChangesSlideTrack up = ChangesSlideTrack.Toward(Source, aboveRow, Viewport, ChangesGroupKind.Unstaged);
        ChangesSlideTrack down = ChangesSlideTrack.Toward(Source, belowRow, Viewport, ChangesGroupKind.Staged);

        Assert.True(up.FadesOut);
        Assert.Equal(new Point(Source.Left, Viewport.Top - RowHeight), up.End);
        Assert.True(down.FadesOut);
        Assert.Equal(new Point(Source.Left, Viewport.Bottom), down.End);
    }

    [Fact]
    public void A_row_the_list_has_not_made_is_above_when_it_is_staged_and_below_when_it_is_unstaged()
    {
        ChangesSlideTrack staged = ChangesSlideTrack.Toward(Source, null, Viewport, ChangesGroupKind.Staged);
        ChangesSlideTrack unstaged = ChangesSlideTrack.Toward(Source, null, Viewport, ChangesGroupKind.Unstaged);

        Assert.Equal(Viewport.Top - RowHeight, staged.End.Y);
        Assert.Equal(Viewport.Bottom, unstaged.End.Y);
        Assert.True(staged.FadesOut && unstaged.FadesOut);
    }

    [Fact]
    public void The_pose_starts_on_the_old_row_eases_out_and_ends_on_the_new_one()
    {
        var track = new ChangesSlideTrack(new Point(0, 300), new Point(0, 100), false);

        ChangesSlidePose start = ChangesSlideMotion.PoseAt(track, 0);
        ChangesSlidePose middle = ChangesSlideMotion.PoseAt(track, ChangesSlideMotion.SlideSeconds / 2);
        ChangesSlidePose end = ChangesSlideMotion.PoseAt(track, ChangesSlideMotion.SlideSeconds);
        ChangesSlidePose later = ChangesSlideMotion.PoseAt(track, ChangesSlideMotion.SlideSeconds * 3);

        Assert.Equal(new ChangesSlidePose(0, 0, 1, 1), start);
        Assert.InRange(middle.OffsetY, -200 + Tolerance, -100 - Tolerance);
        Assert.Equal(1, middle.Opacity);
        Assert.Equal(1, middle.CardOpacity);
        Assert.Equal(-200, end.OffsetY, Tolerance);
        Assert.Equal(0, end.OffsetX, Tolerance);
        Assert.Equal(1, end.Opacity);
        Assert.Equal(0, end.CardOpacity, Tolerance);
        Assert.Equal(end, later);
    }

    [Fact]
    public void A_ghost_that_leaves_the_viewport_stays_opaque_over_the_rows_and_fades_only_at_the_edge()
    {
        const double Distance = 288;
        const double NearTheEnd = 0.9;
        var track = new ChangesSlideTrack(new Point(0, 300), new Point(0, 300 - Distance), true);
        double fadeStart = ChangesSlideMotion.SlideSeconds * ChangesSlideMotion.EdgeFadeStart;
        double[] opacities = [.. Enumerable.Range(0, 23).Select(step => ChangesSlideMotion.PoseAt(track, step * 0.01).Opacity)];

        ChangesSlidePose third = ChangesSlideMotion.PoseAt(track, ChangesSlideMotion.SlideSeconds * 0.3);
        ChangesSlidePose middle = ChangesSlideMotion.PoseAt(track, ChangesSlideMotion.SlideSeconds / 2);
        ChangesSlidePose fading = ChangesSlideMotion.PoseAt(track, fadeStart);
        ChangesSlidePose late = ChangesSlideMotion.PoseAt(track, ChangesSlideMotion.SlideSeconds * NearTheEnd);
        ChangesSlidePose end = ChangesSlideMotion.PoseAt(track, ChangesSlideMotion.SlideSeconds);

        Assert.True(third.OffsetY < -Distance / 2, "The ghost is past half its way.");
        Assert.Equal(1, third.Opacity);
        Assert.Equal(1, middle.Opacity);
        Assert.Equal(1, fading.Opacity);
        Assert.True(-fading.OffsetY >= Distance * NearTheEnd, "The fade starts only when the ghost is all but at the edge.");
        Assert.InRange(late.Opacity, Tolerance, 1 - Tolerance);
        Assert.Equal(0, end.Opacity, Tolerance);
        Assert.Equal(opacities.OrderDescending(), opacities);
    }

    [Fact]
    public void A_long_gap_between_frames_moves_the_slide_on_by_one_short_frame_only()
    {
        Assert.Equal(ChangesSlideMotion.MaxFrameSeconds, ChangesSlideMotion.StepOf(5));
        Assert.Equal(0.016, ChangesSlideMotion.StepOf(0.016), Tolerance);
        Assert.Equal(0, ChangesSlideMotion.StepOf(-1));
    }
}
