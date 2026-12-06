using System.Windows.Media.Animation;
using cGitDiff.Palette;

namespace cGitDiff.Tests.Palette;

/// <summary>The ease follows the cubic Bézier curve it is given, as CSS cubic-bezier() draws it, from rest at 0 to rest at 1.</summary>
public sealed class PaletteSplineEaseTests
{
    private const double Tolerance = 0.005;
    private const int Samples = 100;

    private static PaletteSplineEase SoftStartLongSettle()
    {
        return new PaletteSplineEase { Spline = new KeySpline(0.2, 0, 0, 1) };
    }

    [Fact]
    public void WithoutASpline_TheEaseIsLinear()
    {
        Assert.Equal(0.3, new PaletteSplineEase().Ease(0.3), Tolerance);
    }

    [Fact]
    public void TheEase_StartsAtZero_AndEndsAtOne()
    {
        var ease = SoftStartLongSettle();

        Assert.Equal(0, ease.Ease(0));
        Assert.Equal(1, ease.Ease(1));
    }

    [Fact]
    public void TheEase_IsOnTheCurve_WhereTheCurvePointIsKnown()
    {
        // Half way along its parameter, cubic-bezier(0.2, 0, 0, 1) is at time 0.2 and progress 0.5.
        Assert.Equal(0.5, SoftStartLongSettle().Ease(0.2), Tolerance);
    }

    [Fact]
    public void TheEase_NeverGoesBack()
    {
        var ease = SoftStartLongSettle();
        var previous = ease.Ease(0);

        for (var sample = 1; sample <= Samples; sample++)
        {
            var next = ease.Ease((double)sample / Samples);
            Assert.True(next >= previous, $"The ease went back at {sample}/{Samples}.");
            previous = next;
        }
    }

    [Fact]
    public void AFrozenCopy_EasesTheSame()
    {
        var ease = SoftStartLongSettle();

        var copy = Assert.IsType<PaletteSplineEase>(ease.GetCurrentValueAsFrozen());

        Assert.True(copy.IsFrozen);
        Assert.Equal(ease.Ease(0.3), copy.Ease(0.3), Tolerance);
    }
}
