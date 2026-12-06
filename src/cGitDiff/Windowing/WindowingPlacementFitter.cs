using System.Windows;
using cGitDiff.Shell;

namespace cGitDiff.Windowing;

/// <summary>Turns a saved placement into one that can be reached on the screens that exist now.</summary>
public static class WindowingPlacementFitter
{
    private const double TitleStripHeight = 40;
    private const double MinReachableWidth = 120;
    private const double MinReachableHeight = 24;
    private const double Half = 2;

    /// <summary>Keeps the saved place when its title bar can still be grabbed on the virtual screen; otherwise centres it on the primary work area.</summary>
    public static ShellWindowPlacement Fit(ShellWindowPlacement saved, Rect virtualScreen, Rect primaryWorkArea, Size minimum)
    {
        double width = Math.Clamp(saved.Width, Math.Min(minimum.Width, virtualScreen.Width), virtualScreen.Width);
        double height = Math.Clamp(saved.Height, Math.Min(minimum.Height, virtualScreen.Height), virtualScreen.Height);
        var titleStrip = new Rect(saved.Left, saved.Top, width, TitleStripHeight);
        Rect reachable = Rect.Intersect(titleStrip, virtualScreen);

        if (!reachable.IsEmpty && reachable.Width >= MinReachableWidth && reachable.Height >= MinReachableHeight)
        {
            return saved with { Width = width, Height = height };
        }

        double fittedWidth = Math.Min(width, primaryWorkArea.Width);
        double fittedHeight = Math.Min(height, primaryWorkArea.Height);
        double left = primaryWorkArea.Left + ((primaryWorkArea.Width - fittedWidth) / Half);
        double top = primaryWorkArea.Top + ((primaryWorkArea.Height - fittedHeight) / Half);
        return saved with { Left = left, Top = top, Width = fittedWidth, Height = fittedHeight };
    }
}
