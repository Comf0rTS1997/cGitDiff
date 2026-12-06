namespace cGitDiff.Core.History;

/// <summary>Where the hover tooltip goes: centred above its node, or below the node when there is no room above, always inside the map.</summary>
public static class HistoryGlobalTooltipPlacement
{
    private const double Gap = 9;
    private const double FlipClearance = 28;
    private const double Half = 2;

    /// <summary>The top-left corner of the tooltip inside an area; on an axis where the tooltip does not fit it is pinned to the area's start.</summary>
    public static (double X, double Y) Place(double width, double height, double areaWidth, double areaHeight, double nodeCenterX, double nodeTop, double nodeBottom)
    {
        bool fitsAbove = nodeTop - height - FlipClearance >= 0;
        double y = fitsAbove ? nodeTop - Gap - height : nodeBottom + Gap;
        return (KeepInside(nodeCenterX - (width / Half), width, areaWidth), KeepInside(y, height, areaHeight));
    }

    private static double KeepInside(double start, double size, double area)
    {
        return Math.Clamp(start, 0, Math.Max(0, area - size));
    }
}
