using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace cGitDiff.Stash;

/// <summary>What one flight draws in the overlay once its stash has worked: the crumpling rows and the ball, clipped at the rim of the bin, stepped by a timeline.</summary>
internal sealed class StashTossFlightView : IDisposable
{
    private readonly StashTossFlight flight;
    private readonly StashTossTimeline timeline;
    private readonly IReadOnlyList<StashTossTile> tiles;
    private readonly StashTossBall? ball;
    private bool tilesSettled;

    private StashTossFlightView(StashTossFlight flight, StashTossTimeline timeline, IReadOnlyList<StashTossTile> tiles, StashTossBall? ball, Geometry rimClip)
    {
        this.flight = flight;
        this.timeline = timeline;
        this.tiles = tiles;
        this.ball = ball;
        Root = new Canvas { Clip = rimClip, IsHitTestVisible = false };

        foreach (StashTossTile tile in tiles)
        {
            Root.Children.Add(tile.Element);
        }

        if (ball is not null)
        {
            Root.Children.Add(ball);
        }

        Apply(timeline.Frame);
    }

    /// <summary>The canvas that goes into the overlay; its clip is the area above the rim of the bin.</summary>
    public Canvas Root { get; }

    public StashTossFlight Flight => flight;

    public StashTossTimeline Timeline => timeline;

    public IReadOnlyList<StashTossTile> Tiles => tiles;

    public StashTossBall? Ball => ball;

    /// <summary>A flight whose rows were photographed crumples them into a ball; without rows only the bin's lid takes part.</summary>
    public static StashTossFlightView Create(StashTossFlight flight, IReadOnlyList<StashTossTile> tiles, FrameworkElement overlay, Rect mouth)
    {
        var rimClip = new RectangleGeometry(new Rect(0, 0, overlay.ActualWidth, mouth.Top));
        rimClip.Freeze();

        if (tiles.Count == 0)
        {
            return new StashTossFlightView(flight, StashTossTimeline.WithoutBall(), [], null, rimClip);
        }

        var ball = new StashTossBall();
        Rect union = tiles.Aggregate(Rect.Empty, (all, tile) => Rect.Union(all, tile.Bounds));
        var start = new Point(union.Left + (union.Width / 2), union.Top + (union.Height / 2));
        var track = StashTossTrack.Between(start, mouth, ball.Width, 0);
        return new StashTossFlightView(flight, new StashTossTimeline(track), tiles, ball, rimClip);
    }

    /// <summary>Steps the flight; false once it has landed.</summary>
    public bool Advance(double seconds)
    {
        StashTossStep step = timeline.Advance(seconds);
        Apply(timeline.Frame);

        if (step.HasFlag(StashTossStep.TookOff))
        {
            flight.TakeOff();
        }

        if (step.HasFlag(StashTossStep.Landed))
        {
            flight.Land();
        }

        return !timeline.IsDone;
    }

    public void Dispose()
    {
        Root.Children.Clear();
        flight.Abandon();
    }

    private void Apply(StashTossFrame frame)
    {
        if (ball is null)
        {
            return;
        }

        ApplyTiles(frame);
        double form = StashTossMotion.FormProgress(frame.CrumpleSeconds);
        ball.Opacity = StashTossMotion.SmoothStep(StashTossMotion.BallFadeStart, StashTossMotion.BallFadeEnd, form);
        ball.Place(frame.Center, frame.Scale, frame.StretchY, frame.Angle);
    }

    private void ApplyTiles(StashTossFrame frame)
    {
        if (tilesSettled)
        {
            return;
        }

        for (int index = 0; index < tiles.Count; index++)
        {
            StashTossTile tile = tiles[index];
            double progress = StashTossMotion.TileProgress(index, tiles.Count, frame.CrumpleSeconds);
            tile.Apply(StashTossMotion.TilePose(index, tile.Bounds.Size, tile.Center, frame.Center, ball!.Width, progress));
        }

        // The rows are fully faded once the ball is formed, so they stop costing a frame each.
        tilesSettled = frame.CrumpleSeconds >= StashTossMotion.CrumpleSeconds;
    }
}
