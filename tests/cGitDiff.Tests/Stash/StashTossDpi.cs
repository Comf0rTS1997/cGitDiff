using System.Windows;
using System.Windows.Media;

namespace cGitDiff.Tests.Stash;

/// <summary>Gives a laid-out visual tree another DPI without a window; the WPF fixture pinned 100 % first, so the DPI of every tree made later stays put.</summary>
internal static class StashTossDpi
{
    public static void Apply(Visual root, double scale)
    {
        VisualTreeHelper.SetRootDpi(root, new DpiScale(scale, scale));
    }
}
