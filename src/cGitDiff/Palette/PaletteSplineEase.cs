using System.Windows;
using System.Windows.Media.Animation;

namespace cGitDiff.Palette;

/// <summary>Eases along a cubic Bézier curve given by its two control points, in the order CSS cubic-bezier() and the design tools list them.</summary>
public sealed class PaletteSplineEase : Freezable, IEasingFunction
{
    private static readonly KeySpline Linear = Frozen(new KeySpline());

    public static readonly DependencyProperty SplineProperty = DependencyProperty.Register(
        nameof(Spline),
        typeof(KeySpline),
        typeof(PaletteSplineEase),
        new PropertyMetadata(Linear));

    public KeySpline Spline
    {
        get => (KeySpline)GetValue(SplineProperty);
        set => SetValue(SplineProperty, value);
    }

    public double Ease(double normalizedTime)
    {
        return Spline.GetSplineProgress(normalizedTime);
    }

    protected override Freezable CreateInstanceCore()
    {
        return new PaletteSplineEase();
    }

    private static KeySpline Frozen(KeySpline spline)
    {
        spline.Freeze();
        return spline;
    }
}
