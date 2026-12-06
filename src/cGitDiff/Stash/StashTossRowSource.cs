using System.Windows;

namespace cGitDiff.Stash;

/// <summary>A row that is on screen and the part of it that shows, in the coordinates of the row itself.</summary>
public readonly record struct StashTossSourceRow(FrameworkElement Element, Rect Visible);

/// <summary>A view that shows the files a stash may take and can hand out the rows that are on screen, so the toss can crumple them.</summary>
public interface IStashTossRowSource
{
    /// <summary>The visible rows of the files the request takes, top to bottom, at most the given number.</summary>
    IReadOnlyList<StashTossSourceRow> VisibleRows(StashTossRequest request, int maximum);
}
