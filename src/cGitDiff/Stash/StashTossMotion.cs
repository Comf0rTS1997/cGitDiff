using System.Windows;
using System.Windows.Media.Animation;

namespace cGitDiff.Stash;

/// <summary>Where a crumpling row ends up, as offsets and factors against the row's own place and size.</summary>
internal readonly record struct StashTossTilePose(double OffsetX, double OffsetY, double ScaleX, double ScaleY, double Angle, double Opacity, double PaperOpacity);

/// <summary>Every duration, distance and easing of the toss in one place, with the small formulas that turn them into poses.</summary>
internal static class StashTossMotion
{
    public const int MaxRows = 8;
    public const double Half = 0.5;
    public const double CrumpleSeconds = 0.30;
    public const double TossMinSeconds = 0.60;
    public const double TossMaxSeconds = 0.80;
    public const double TossFullDistance = 1200;
    public const double RiseFraction = 0.28;
    public const double RiseMin = 56;
    public const double RiseMax = 180;
    public const double ApexClearance = 40;
    public const double RiseFloor = 8;
    public const double EdgeMargin = 4;
    public const double SpinDegrees = 220;
    public const double LaunchStretch = 0.12;
    public const double LaunchStretchSeconds = 0.12;
    public const double FormStartScale = 0.6;
    public const double MouthFill = 0.8;
    public const double MinLandScale = 0.15;
    public const double ShrinkStartFraction = 0.65;
    public const double TileStaggerSeconds = 0.012;
    public const double TileFillWidth = 0.9;
    public const double TileFillHeight = 0.45;
    public const double TileTurnBase = 14;
    public const double TileTurnStep = 11;
    public const int TileTurnVariants = 3;
    public const int TileTurnSides = 2;
    public const double PaperFadeStart = 0;
    public const double PaperFadeEnd = 0.3;
    public const double TileFadeStart = 0.5;
    public const double TileFadeEnd = 0.95;
    public const double BallFadeStart = 0.4;
    public const double BallFadeEnd = 0.85;
    public const double NoBallDwellSeconds = 0.26;
    public const double MaxFrameSeconds = 0.1;

    /// <summary>A stash that ends sooner never shows the cover, so a quick one does not flicker.</summary>
    public const double CoverDelaySeconds = 0.15;
    public const double CoverFadeInSeconds = 0.12;
    public const double CoverFadeOutSeconds = 0.12;

    public static readonly EasingFunctionBase CrumpleEase = Frozen(new CubicEase { EasingMode = EasingMode.EaseInOut });
    public static readonly EasingFunctionBase ShrinkEase = Frozen(new SineEase { EasingMode = EasingMode.EaseInOut });
    public static readonly EasingFunctionBase FadeEase = Frozen(new QuadraticEase { EasingMode = EasingMode.EaseOut });

    public static double DurationFor(double distance)
    {
        return TossMinSeconds + ((TossMaxSeconds - TossMinSeconds) * Math.Clamp(distance / TossFullDistance, 0, 1));
    }

    /// <summary>How high above the start the ball rises; the apex always clears the mouth by a margin, even when the mouth sits above the start.</summary>
    public static double RiseFor(double distance, double deltaY)
    {
        return Math.Max(Math.Clamp(distance * RiseFraction, RiseMin, RiseMax), ApexClearance - deltaY);
    }

    public static double Lerp(double from, double to, double amount)
    {
        return from + ((to - from) * amount);
    }

    public static double SmoothStep(double edgeStart, double edgeEnd, double value)
    {
        double amount = Math.Clamp((value - edgeStart) / (edgeEnd - edgeStart), 0, 1);
        return amount * amount * (3 - (2 * amount));
    }

    /// <summary>How far the ball has formed, from 0 to 1, after the given seconds of crumpling.</summary>
    public static double FormProgress(double crumpleSeconds)
    {
        return CrumpleEase.Ease(Math.Clamp(crumpleSeconds / CrumpleSeconds, 0, 1));
    }

    /// <summary>How far one row has folded; later rows start a little later and all finish together.</summary>
    public static double TileProgress(int index, int count, double crumpleSeconds)
    {
        double span = CrumpleSeconds - ((count - 1) * TileStaggerSeconds);
        double amount = Math.Clamp((crumpleSeconds - (index * TileStaggerSeconds)) / span, 0, 1);
        return CrumpleEase.Ease(amount);
    }

    public static StashTossTilePose TilePose(int index, Size size, Point center, Point ballCenter, double ballDiameter, double progress)
    {
        double turn = (TileTurnBase + (TileTurnStep * (index % TileTurnVariants))) * (index % TileTurnSides == 0 ? 1 : -1);
        double scaleX = Lerp(1, ballDiameter * TileFillWidth / size.Width, progress);
        double scaleY = Lerp(1, ballDiameter * TileFillHeight / size.Height, progress);
        double opacity = 1 - SmoothStep(TileFadeStart, TileFadeEnd, progress);
        double paper = SmoothStep(PaperFadeStart, PaperFadeEnd, progress);
        return new StashTossTilePose(Lerp(0, ballCenter.X - center.X, progress), Lerp(0, ballCenter.Y - center.Y, progress), scaleX, scaleY, turn * progress, opacity, paper);
    }

    private static T Frozen<T>(T easing)
        where T : Freezable
    {
        easing.Freeze();
        return easing;
    }
}
