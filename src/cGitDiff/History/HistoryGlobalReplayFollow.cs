namespace cGitDiff.History;

/// <summary>The pan that keeps the newest node of a replay in view: how far it lies outside the safe band, and how much of that one frame closes.</summary>
internal static class HistoryGlobalReplayFollow
{
    /// <summary>Room kept beside the node so it never sits on the window edge.</summary>
    internal const double MarginSide = 60;

    /// <summary>Room kept above the node for its tooltip, which opens upward.</summary>
    internal const double MarginTop = 170;

    /// <summary>Room kept below the node for the row of floating controls.</summary>
    internal const double MarginBottom = 90;

    /// <summary>How long the pan takes to close about two thirds of the way to the band, in seconds.</summary>
    internal const double SettleSeconds = 0.18;

    /// <summary>How far past the band a fast node may run before the pan stops easing and catches up, so the node and its tooltip stay in view.</summary>
    internal const double MaxLagPixels = 24;

    private const double MaxSideShare = 0.4;
    private const double MaxBottomShare = 0.2;

    /// <summary>The screen shift that brings a node inside the band; zero while it is inside already.</summary>
    internal static (double X, double Y) Needed(double nodeX, double nodeY, double width, double height)
    {
        double side = Math.Min(MarginSide, width * MaxSideShare);
        double top = Math.Min(MarginTop, height * MaxSideShare);
        double bottom = Math.Min(MarginBottom, height * MaxBottomShare);
        return (Shift(nodeX, side, width - side), Shift(nodeY, top, height - bottom));
    }

    /// <summary>How far to pan on one axis this frame: the eased share of the gap, but at least what keeps the node within the max lag.</summary>
    internal static double Step(double needed, TimeSpan elapsed)
    {
        if (needed == 0)
        {
            return 0;
        }

        return needed * Math.Max(Share(elapsed), 1 - (MaxLagPixels / Math.Abs(needed)));
    }

    /// <summary>The share of the remaining distance one frame of this length closes.</summary>
    internal static double Share(TimeSpan elapsed)
    {
        return 1 - Math.Exp(-elapsed.TotalSeconds / SettleSeconds);
    }

    private static double Shift(double position, double low, double high)
    {
        if (position < low)
        {
            return low - position;
        }

        return position > high ? high - position : 0;
    }
}
