using System.Windows;

namespace cGitDiff.Changes;

/// <summary>Where a ghost starts and ends in the space of the overlay, and whether it fades out because its row lands out of sight.</summary>
internal readonly record struct ChangesSlideTrack(Point Start, Point End, bool FadesOut)
{
    /// <summary>The track from where a row was to where it lands, or to just past the nearer edge of the viewport when it lands out of sight.</summary>
    public static ChangesSlideTrack Toward(Rect from, Rect? landing, Rect viewport, ChangesGroupKind group)
    {
        if (landing is { } row && IsInSight(row, viewport))
        {
            return new ChangesSlideTrack(from.TopLeft, row.TopLeft, false);
        }

        // A row the list has not made has no place yet, but the staged group always sits above the unstaged one.
        bool above = landing is { } known ? known.Top < viewport.Top : group == ChangesGroupKind.Staged;
        double edge = above ? viewport.Top - from.Height : viewport.Bottom;
        return new ChangesSlideTrack(from.TopLeft, new Point(from.Left, edge), true);
    }

    public static bool IsInSight(Rect row, Rect viewport)
    {
        return Math.Min(row.Bottom, viewport.Bottom) - Math.Max(row.Top, viewport.Top) > 0;
    }
}
