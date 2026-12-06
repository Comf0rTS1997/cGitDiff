using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using cGitDiff.Stash;

namespace cGitDiff.Changes;

/// <summary>A row a moved file leaves, as it shows now, in the space of the overlay.</summary>
internal readonly record struct ChangesSlideSourceRow(ListBoxItem Row, Rect Bounds, ChangesSlideMove Move);

/// <summary>Reads what the slide needs from the file list: its viewport and where the rows of moved files are, in the space of the overlay.</summary>
internal static class ChangesSlideRows
{
    /// <summary>The part of the list that shows rows, or null while the list has no layout.</summary>
    public static Rect? ViewportIn(ListBox list, Visual space)
    {
        if (StashTossTreeSearch.Find<ScrollContentPresenter>(list) is not { ActualWidth: > 0, ActualHeight: > 0 } viewport)
        {
            return null;
        }

        return BoundsIn(viewport, space);
    }

    /// <summary>The rows the moves leave that show at least in part, top to bottom, at most the given number.</summary>
    public static List<ChangesSlideSourceRow> Leaving(ListBox list, Visual space, Rect viewport, IReadOnlyList<ChangesSlideMove> moves, int maximum)
    {
        var found = new List<ChangesSlideSourceRow>();

        if (StashTossTreeSearch.Find<VirtualizingPanel>(list) is not { } panel)
        {
            return found;
        }

        Dictionary<ChangesFileItem, ChangesSlideMove> byRow = moves.ToDictionary(move => move.From);

        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(panel); index++)
        {
            if (VisualTreeHelper.GetChild(panel, index) is not ListBoxItem { DataContext: ChangesFileItem file, ActualHeight: > 0 } row || !byRow.TryGetValue(file, out ChangesSlideMove? move))
            {
                continue;
            }

            Rect bounds = BoundsIn(row, space);

            if (ChangesSlideTrack.IsInSight(bounds, viewport))
            {
                found.Add(new ChangesSlideSourceRow(row, bounds, move));
            }
        }

        found.Sort(static (upper, lower) => upper.Bounds.Top.CompareTo(lower.Bounds.Top));

        if (found.Count > maximum)
        {
            found.RemoveRange(maximum, found.Count - maximum);
        }

        return found;
    }

    /// <summary>The row that shows the given file now, or null while the list has no row for it.</summary>
    public static ListBoxItem? RowOf(ListBox list, ChangesFileItem file)
    {
        return list.ItemContainerGenerator.ContainerFromItem(file) is ListBoxItem { ActualHeight: > 0 } row && list.IsAncestorOf(row) ? row : null;
    }

    public static Rect BoundsIn(FrameworkElement element, Visual space)
    {
        return element.TransformToVisual(space).TransformBounds(new Rect(element.RenderSize));
    }
}
