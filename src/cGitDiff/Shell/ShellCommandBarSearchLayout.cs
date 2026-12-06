namespace cGitDiff.Shell;

/// <summary>Where the search box sits in the free middle of the command bar, in whole pixels from the left edge of that space.</summary>
public readonly record struct ShellCommandBarSearchLayout(double Left, double Width)
{
    /// <summary>Centred on the bar while it fits, narrower down to the minimum to stay centred, then off-centre, and never outside the free space.</summary>
    public static ShellCommandBarSearchLayout Fit(double freeWidth, double barCenter, double preferredWidth, double minWidth)
    {
        var free = Math.Max(0, freeWidth);
        var centered = 2 * Math.Max(0, Math.Min(barCenter, free - barCenter));
        var width = Math.Floor(Math.Min(preferredWidth, Math.Max(centered, Math.Min(minWidth, free))));
        var left = Math.Clamp(Math.Round(barCenter - (width / 2)), 0, Math.Floor(free - width));
        return new ShellCommandBarSearchLayout(left, width);
    }
}
