using System.Windows;

namespace cGitDiff.Stash;

[Flags]
internal enum StashTossStep
{
    None = 0,
    TookOff = 1,
    Landed = 2,
}

internal enum StashTossPhase
{
    Crumpling,
    Flying,
    Dwelling,
    Done,
}

/// <summary>How one ball looks at an instant.</summary>
internal readonly record struct StashTossFrame(double CrumpleSeconds, Point Center, double Scale, double StretchY, double Angle);

/// <summary>The life of one ball from crumple to landing, a pure function of the seconds since its stash worked.</summary>
internal sealed class StashTossTimeline
{
    private readonly StashTossTrack? track;
    private double elapsed;

    public StashTossTimeline(StashTossTrack track)
    {
        this.track = track;
    }

    /// <summary>A flight without a ball, for a stash with no row in sight: the lid opens and closes and nothing flies.</summary>
    private StashTossTimeline()
    {
    }

    public double Elapsed => elapsed;

    public StashTossPhase Phase => PhaseAt(elapsed);

    public bool IsDone => elapsed >= Length;

    public bool HasBall => track is not null;

    public StashTossTrack? Track => track;

    public StashTossFrame Frame => FrameAt(elapsed);

    private double Length => track is null ? StashTossMotion.NoBallDwellSeconds : StashTossMotion.CrumpleSeconds + track.Arc.Duration;

    private double TakeOffTime => track is null ? 0 : StashTossMotion.CrumpleSeconds;

    public static StashTossTimeline WithoutBall()
    {
        return new StashTossTimeline();
    }

    /// <summary>Moves the clock on; a long gap counts as one short frame so a stalled window does not skip the toss.</summary>
    public StashTossStep Advance(double seconds)
    {
        double before = elapsed;
        elapsed = Math.Min(elapsed + Math.Clamp(seconds, 0, StashTossMotion.MaxFrameSeconds), Length);
        var step = StashTossStep.None;

        if (!HasTakenOffAt(before) && HasTakenOffAt(elapsed))
        {
            step |= StashTossStep.TookOff;
        }

        if (before < Length && elapsed >= Length)
        {
            step |= StashTossStep.Landed;
        }

        return step;
    }

    private bool HasTakenOffAt(double time)
    {
        return time > 0 && time >= TakeOffTime;
    }

    private StashTossPhase PhaseAt(double time)
    {
        if (time >= Length)
        {
            return StashTossPhase.Done;
        }

        if (track is null)
        {
            return StashTossPhase.Dwelling;
        }

        return time < StashTossMotion.CrumpleSeconds ? StashTossPhase.Crumpling : StashTossPhase.Flying;
    }

    private StashTossFrame FrameAt(double time)
    {
        if (track is null)
        {
            return new StashTossFrame(0, default, 1, 1, 0);
        }

        if (time < StashTossMotion.CrumpleSeconds)
        {
            double scale = StashTossMotion.Lerp(StashTossMotion.FormStartScale, 1, StashTossMotion.FormProgress(time));
            return new StashTossFrame(time, track.Start, scale, 1, 0);
        }

        return FlightPose(track, Math.Min(time - StashTossMotion.CrumpleSeconds, track.Arc.Duration));
    }

    private static StashTossFrame FlightPose(StashTossTrack ball, double flight)
    {
        double duration = ball.Arc.Duration;
        double shrink = Math.Clamp((flight / duration - StashTossMotion.ShrinkStartFraction) / (1 - StashTossMotion.ShrinkStartFraction), 0, 1);
        double scale = StashTossMotion.Lerp(1, ball.LandScale, StashTossMotion.ShrinkEase.Ease(shrink));
        double launch = Math.Clamp(flight / StashTossMotion.LaunchStretchSeconds, 0, 1);
        double stretch = 1 + (StashTossMotion.LaunchStretch * Math.Sin(Math.PI * launch));
        double angle = StashTossMotion.SpinDegrees * flight / duration;
        return new StashTossFrame(StashTossMotion.CrumpleSeconds, ball.Arc.At(flight), scale, stretch, angle);
    }
}
