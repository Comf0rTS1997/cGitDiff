using System.Windows;
using cGitDiff.Settings;
using cGitDiff.Shell;

namespace cGitDiff.Windowing;

/// <summary>Gives a window the size, place and maximized state it had last time and remembers them when it closes.</summary>
public sealed class WindowingPlacementKeeper
{
    private const double CascadeStep = 32;

    private readonly ISettingsStore settings;

    public WindowingPlacementKeeper(ISettingsStore settings)
    {
        this.settings = settings;
    }

    /// <summary>Call before the window is shown; a window whose kind already has siblings open is shifted by a cascade step each so it does not hide them.</summary>
    public void Attach(Window window, int openSiblings)
    {
        Restore(window, openSiblings);
        window.Closing += (_, _) => Remember(window.GetType(), window.RestoreBounds, window.WindowState);
    }

    private void Restore(Window window, int openSiblings)
    {
        if (!settings.Get<WindowingPlacementSettings>().Windows.TryGetValue(KeyOf(window.GetType()), out ShellWindowPlacement? saved))
        {
            return;
        }

        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        double shift = openSiblings * CascadeStep;
        ShellWindowPlacement shifted = saved with { Left = saved.Left + shift, Top = saved.Top + shift };
        ShellWindowPlacement fitted = WindowingPlacementFitter.Fit(shifted, screen, SystemParameters.WorkArea, new Size(window.MinWidth, window.MinHeight));
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = fitted.Left;
        window.Top = fitted.Top;

        if (window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
        {
            window.Width = fitted.Width;
            window.Height = fitted.Height;
            window.WindowState = fitted.IsMaximized ? WindowState.Maximized : WindowState.Normal;
        }
    }

    internal void Remember(Type windowKind, Rect bounds, WindowState state)
    {
        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        var placement = new ShellWindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height, state == WindowState.Maximized);
        settings.Update<WindowingPlacementSettings>(current => current.WithWindow(KeyOf(windowKind), placement));
    }

    private static string KeyOf(Type windowKind)
    {
        return windowKind.FullName ?? windowKind.Name;
    }
}
