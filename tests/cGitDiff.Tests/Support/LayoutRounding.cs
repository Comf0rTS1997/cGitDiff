using System.Windows.Media;

namespace cGitDiff.Tests.Support;

/// <summary>Gives a size in DIPs as WPF layout rounds it to whole device pixels at the DPI of a visual.</summary>
public static class LayoutRounding
{
    public static double Round(Visual visual, double dips)
    {
        var scale = VisualTreeHelper.GetDpi(visual).DpiScaleY;
        return Math.Round(dips * scale) / scale;
    }
}
