using System.Windows;

namespace cGitDiff.Palette;

/// <summary>Where the open palette card rests in whole pixels of the overlay, and where the search box it grows out of sits as seen from the card.</summary>
public readonly record struct PalettePlacement(double Left, double Top, double Width, Rect? From)
{
    /// <summary>Puts the query bar over the anchor, centred on it, and keeps the whole card inside the overlay.</summary>
    public static PalettePlacement Anchored(Size overlay, Rect anchor, double cardWidth, double queryCenter, double edge)
    {
        var width = FitWidth(overlay.Width, cardWidth, edge);
        var center = anchor.Left + (anchor.Width / 2);
        var left = Math.Round(Math.Clamp(center - (width / 2), edge, Math.Max(edge, overlay.Width - edge - width)));
        var top = Math.Round(Math.Max(0, anchor.Top + (anchor.Height / 2) - queryCenter));
        var fromWidth = Math.Min(anchor.Width, width);
        var from = new Rect(Math.Round(center - (fromWidth / 2)) - left, Math.Round(anchor.Top) - top, fromWidth, anchor.Height);
        return new PalettePlacement(left, top, width, from);
    }

    /// <summary>Centres the card at the given top when there is no anchor to grow from, so it opens at its full width.</summary>
    public static PalettePlacement Centered(Size overlay, double cardWidth, double top, double edge)
    {
        var width = FitWidth(overlay.Width, cardWidth, edge);
        var left = Math.Round((overlay.Width - width) / 2);
        return new PalettePlacement(left, top, width, null);
    }

    private static double FitWidth(double overlayWidth, double cardWidth, double edge)
    {
        return Math.Floor(Math.Max(0, Math.Min(cardWidth, overlayWidth - (2 * edge))));
    }
}
