using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace cGitDiff.Changes;

/// <summary>One moved row on its way: its ghost, the row it lands on, which stays hidden until the ghost arrives, and its time.</summary>
internal sealed class ChangesSlideFlight
{
    private ListBoxItem? hidden;
    private double seconds;

    public ChangesSlideFlight(ChangesSlideMove move, ChangesSlideGhost ghost)
    {
        Move = move;
        Ghost = ghost;
    }

    public ChangesSlideMove Move { get; }

    public ChangesSlideGhost Ghost { get; }

    /// <summary>Null until the list has laid out the rows the ghost lands among.</summary>
    public ChangesSlideTrack? Track { get; private set; }

    /// <summary>The row the flight keeps hidden so the ghost and the row never show together.</summary>
    public ListBoxItem? HiddenRow => hidden;

    public double Seconds => seconds;

    /// <summary>Aims at the row as the list shows it now; a row out of sight is not hidden, so a row the list recycles is given back at once.</summary>
    public void Aim(ListBoxItem? landing, Rect viewport, Visual space)
    {
        Rect? bounds = landing is null ? null : ChangesSlideRows.BoundsIn(landing, space);
        ChangesSlideTrack track = ChangesSlideTrack.Toward(Ghost.Bounds, bounds, viewport, Move.To.Group);
        Track = track;
        Hide(track.FadesOut ? null : landing);
        Ghost.Apply(ChangesSlideMotion.PoseAt(track, seconds));
    }

    /// <summary>Steps the slide; false once the ghost has arrived and its row shows again.</summary>
    public bool Advance(double step)
    {
        if (Track is not { } track)
        {
            Reveal();
            return false;
        }

        seconds += step;
        Ghost.Apply(ChangesSlideMotion.PoseAt(track, seconds));

        if (ChangesSlideMotion.ProgressAt(seconds) < 1)
        {
            return true;
        }

        Reveal();
        return false;
    }

    /// <summary>Shows the hidden row again; safe to call twice.</summary>
    public void Reveal()
    {
        hidden?.ClearValue(UIElement.OpacityProperty);
        hidden = null;
    }

    private void Hide(ListBoxItem? row)
    {
        if (ReferenceEquals(row, hidden))
        {
            return;
        }

        Reveal();

        if (row is null)
        {
            return;
        }

        // Opacity, not visibility, so the row keeps its layout, its selection and the keyboard focus.
        row.Opacity = ChangesSlideMotion.HiddenOpacity;
        hidden = row;
    }
}
