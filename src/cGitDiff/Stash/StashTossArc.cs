using System.Windows;

namespace cGitDiff.Stash;

/// <summary>A ballistic arc from a start to an end: x runs steadily and y is a parabola of time, with the apex a given rise above the start.</summary>
internal readonly struct StashTossArc
{
    private const double ApexFactor = 2;

    private readonly Point start;
    private readonly double velocityX;
    private readonly double velocityY;

    private StashTossArc(Point start, double velocityX, double velocityY, double gravity, double duration)
    {
        this.start = start;
        this.velocityX = velocityX;
        this.velocityY = velocityY;
        Gravity = gravity;
        Duration = duration;
    }

    /// <summary>Pixels per second squared, pulling down.</summary>
    public double Gravity { get; }

    public double Duration { get; }

    /// <summary>The second at which the ball stops rising.</summary>
    public double ApexTime => -velocityY / Gravity;

    /// <summary>Solves gravity and the launch speed so that the arc reaches the end after the duration and peaks the rise above the start.</summary>
    public static StashTossArc Between(Point start, Point end, double duration, double rise)
    {
        double deltaY = end.Y - start.Y;
        double up = Math.Sqrt(ApexFactor * rise);
        double down = Math.Sqrt(ApexFactor * Math.Max(rise + deltaY, 0));
        double gravity = Math.Pow(up + down, 2) / (duration * duration);
        double velocityY = -Math.Sqrt(ApexFactor * gravity * rise);
        return new StashTossArc(start, (end.X - start.X) / duration, velocityY, gravity, duration);
    }

    public Point At(double seconds)
    {
        double time = Math.Clamp(seconds, 0, Duration);
        return new Point(start.X + (velocityX * time), start.Y + (velocityY * time) + (StashTossMotion.Half * Gravity * time * time));
    }
}
