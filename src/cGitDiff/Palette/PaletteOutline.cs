using System.Windows;

namespace cGitDiff.Palette;

/// <summary>The rounded box of the card that shows while it grows, from the search box's outline out to the card's own.</summary>
public readonly record struct PaletteOutline(Rect Bounds, double Radius)
{
    /// <summary>The outline the given part of the way from one to the other; a curve that overshoots below zero never turns it inside out.</summary>
    public static PaletteOutline Between(PaletteOutline from, PaletteOutline to, double progress)
    {
        var left = Lerp(from.Bounds.Left, to.Bounds.Left, progress);
        var top = Lerp(from.Bounds.Top, to.Bounds.Top, progress);
        var width = Math.Max(0, Lerp(from.Bounds.Width, to.Bounds.Width, progress));
        var height = Math.Max(0, Lerp(from.Bounds.Height, to.Bounds.Height, progress));
        var radius = Math.Max(0, Lerp(from.Radius, to.Radius, progress));
        return new PaletteOutline(new Rect(left, top, width, height), radius);
    }

    private static double Lerp(double from, double to, double amount)
    {
        return from + ((to - from) * amount);
    }
}
