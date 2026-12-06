using System.Windows;
using System.Windows.Media.Animation;
using cGitDiff.Stash;

namespace cGitDiff.Changes;

/// <summary>How far a ghost has moved from where its row was, how much of it shows, and how much of its card.</summary>
internal readonly record struct ChangesSlidePose(double OffsetX, double OffsetY, double Opacity, double CardOpacity);

/// <summary>Every duration, cap and easing of the slide in one place, with the formula that turns a track and a time into a pose.</summary>
internal static class ChangesSlideMotion
{
    /// <summary>At most this many rows slide at once; the other rows of a large stage simply appear.</summary>
    public const int MaxRows = 8;
    public const double SlideSeconds = 0.22;
    public const double MaxFrameSeconds = 0.1;
    public const double HiddenOpacity = 0;

    /// <summary>The card under the picture fades over the last part of the slide, when the ghost is all but on its row.</summary>
    public const double CardFadeStart = 0.8;

    /// <summary>A ghost bound out of sight fades only over the last part of the slide's time, when the ease has all but brought it to the edge.</summary>
    public const double EdgeFadeStart = 0.6;

    public static readonly EasingFunctionBase SlideEase = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });

    /// <summary>The time a frame moves the slide on; a long gap counts as one short frame, so a stall does not make the ghost jump.</summary>
    public static double StepOf(double seconds)
    {
        return Math.Clamp(seconds, 0, MaxFrameSeconds);
    }

    public static double ProgressAt(double seconds)
    {
        return Math.Clamp(seconds / SlideSeconds, 0, 1);
    }

    public static ChangesSlidePose PoseAt(ChangesSlideTrack track, double seconds)
    {
        double progress = ProgressAt(seconds);
        double travel = SlideEase.Ease(progress);
        double opacity = track.FadesOut ? 1 - StashTossMotion.SmoothStep(EdgeFadeStart, 1, progress) : 1;
        double card = 1 - StashTossMotion.SmoothStep(CardFadeStart, 1, progress);
        double offsetX = StashTossMotion.Lerp(0, track.End.X - track.Start.X, travel);
        double offsetY = StashTossMotion.Lerp(0, track.End.Y - track.Start.Y, travel);
        return new ChangesSlidePose(offsetX, offsetY, opacity, card);
    }

    private static T Frozen<T>(T easing)
        where T : Freezable
    {
        easing.Freeze();
        return easing;
    }
}
