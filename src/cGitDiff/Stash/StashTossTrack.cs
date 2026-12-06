using System.Windows;

namespace cGitDiff.Stash;

/// <summary>Where one ball starts and ends and the arc between them, in the coordinates of the overlay.</summary>
internal sealed class StashTossTrack
{
    private StashTossTrack(Point start, Point end, double landScale, double ballDiameter, StashTossArc arc)
    {
        Start = start;
        End = end;
        LandScale = landScale;
        BallDiameter = ballDiameter;
        Arc = arc;
    }

    public Point Start { get; }

    /// <summary>The ball's centre when it has sunk one radius below the rim, so it is hidden by then.</summary>
    public Point End { get; }

    public double LandScale { get; }

    public double BallDiameter { get; }

    public StashTossArc Arc { get; }

    /// <summary>The track from a start to a mouth; the ceiling is the highest the ball's top may go, so the arc never leaves the window.</summary>
    public static StashTossTrack Between(Point start, Rect mouth, double ballDiameter, double ceiling)
    {
        double landScale = Math.Clamp(mouth.Width * StashTossMotion.MouthFill / ballDiameter, StashTossMotion.MinLandScale, 1);
        var end = new Point(mouth.Left + (mouth.Width * StashTossMotion.Half), mouth.Top + (ballDiameter * landScale * StashTossMotion.Half));
        double distance = (end - start).Length;
        double deltaY = end.Y - start.Y;
        double headroom = Math.Max(start.Y - (ballDiameter * StashTossMotion.Half) - StashTossMotion.EdgeMargin - ceiling, StashTossMotion.RiseFloor);
        double rise = Math.Max(Math.Min(StashTossMotion.RiseFor(distance, deltaY), headroom), StashTossMotion.RiseFloor - deltaY);
        var arc = StashTossArc.Between(start, end, StashTossMotion.DurationFor(distance), rise);
        return new StashTossTrack(start, end, landScale, ballDiameter, arc);
    }
}
