using System.Windows;
using System.Windows.Media;

namespace cGitDiff.Stash;

/// <summary>Where the cover of a waiting stash goes: the rows it covers merged into bands of rows that touch, and the middle of the ring.</summary>
internal static class StashTossCoverShape
{
    /// <summary>Rows closer than this belong to one band, so layout rounding never splits a block of rows.</summary>
    public const double TouchingGap = 2;

    /// <summary>The rows as bands of rows that touch, top to bottom, so a row the stash leaves between them stays uncovered.</summary>
    public static IReadOnlyList<Rect> Bands(IEnumerable<Rect> rows)
    {
        var bands = new List<Rect>();

        foreach (Rect row in rows.OrderBy(row => row.Top))
        {
            if (bands.Count > 0 && row.Top <= bands[^1].Bottom + TouchingGap)
            {
                bands[^1] = Rect.Union(bands[^1], row);
                continue;
            }

            bands.Add(row);
        }

        return bands;
    }

    public static Rect Bounds(IReadOnlyList<Rect> bands)
    {
        return bands.Aggregate(Rect.Empty, Rect.Union);
    }

    /// <summary>The bands as one rounded outline in the space of a box whose top left is the given origin.</summary>
    public static Geometry Outline(IReadOnlyList<Rect> bands, Point origin, double radius)
    {
        var outline = new GeometryGroup { FillRule = FillRule.Nonzero };

        foreach (Rect band in bands)
        {
            outline.Children.Add(new RectangleGeometry(new Rect(band.Left - origin.X, band.Top - origin.Y, band.Width, band.Height), radius, radius));
        }

        outline.Freeze();
        return outline;
    }

    /// <summary>The middle of the tallest band, so the ring never sits on a row the stash leaves.</summary>
    public static Point RingCenter(IReadOnlyList<Rect> bands)
    {
        Rect tallest = bands.MaxBy(band => band.Height);
        return new Point(tallest.Left + (tallest.Width * StashTossMotion.Half), tallest.Top + (tallest.Height * StashTossMotion.Half));
    }
}
