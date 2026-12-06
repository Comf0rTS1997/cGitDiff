using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using cGitDiff.Stash;
using cGitDiff.Themes;

namespace cGitDiff.Changes;

/// <summary>The layer over the file list where the rows of files that change group slide from their old place to their new one.</summary>
public sealed class ChangesSlideOverlay : Canvas
{
    private readonly List<ChangesSlideFlight> flights = [];
    private ChangesSlide? slide;
    private ListBox? list;
    private IStashTossFrames? frames;
    private TimeSpan? lastFrame;
    private Rect clipped = Rect.Empty;
    private bool tracksLayout;

    public ChangesSlideOverlay()
    {
        IsHitTestVisible = false;
        Focusable = false;
    }

    internal IReadOnlyList<ChangesSlideFlight> Flights => flights;

    internal bool TracksLayout => tracksLayout;

    /// <summary>Starts listening to the moves of a page's list; a second call replaces the first.</summary>
    internal void Attach(ChangesSlide source, ListBox rows, IStashTossFrames frameSource)
    {
        Detach();
        slide = source;
        list = rows;
        frames = frameSource;
        source.Leaving += OnLeaving;
        source.Arrived += OnArrived;
    }

    /// <summary>Stops listening and ends every slide; safe to call twice.</summary>
    public void Detach()
    {
        if (slide is not null)
        {
            slide.Leaving -= OnLeaving;
            slide.Arrived -= OnArrived;
        }

        Cancel();
        slide = null;
        list = null;
        frames = null;
    }

    /// <summary>Ends every slide at once and shows every row a slide hid; safe to call twice.</summary>
    public void Cancel()
    {
        foreach (ChangesSlideFlight flight in flights)
        {
            flight.Reveal();
        }

        flights.Clear();
        Children.Clear();
        frames?.Stop();
        lastFrame = null;
        StopTrackingLayout();
    }

    /// <summary>Steps every slide to the given time of the frame source.</summary>
    internal void Advance(TimeSpan now)
    {
        double step = lastFrame is { } last ? ChangesSlideMotion.StepOf((now - last).TotalSeconds) : 0;
        lastFrame = now;

        try
        {
            for (int index = flights.Count - 1; index >= 0; index--)
            {
                if (!flights[index].Advance(step))
                {
                    Children.Remove(flights[index].Ghost.Element);
                    flights.RemoveAt(index);
                }
            }
        }
        catch (Exception fault) when (!StashTossFaults.IsCritical(fault))
        {
            Fail(fault);
            return;
        }

        if (flights.Count == 0)
        {
            Cancel();
        }
    }

    private void OnLeaving(object? sender, IReadOnlyList<ChangesSlideMove> moves)
    {
        Guard(() => Capture(moves));
    }

    private void OnArrived(object? sender, IReadOnlyList<ChangesSlideMove> moves)
    {
        Guard(Land);
    }

    // The list may scroll or recycle rows after the move, so every layout pass aims the ghosts at the rows anew.
    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        Guard(Aim);
    }

    private void Capture(IReadOnlyList<ChangesSlideMove> moves)
    {
        // A move while others slide ends them first, so no row stays hidden and no ghost is left behind.
        Cancel();

        if (!MotionScope.GetAnimationsOn(this) || list is null || ChangesSlideRows.ViewportIn(list, this) is not { } viewport)
        {
            return;
        }

        foreach (ChangesSlideSourceRow source in ChangesSlideRows.Leaving(list, this, viewport, moves, ChangesSlideMotion.MaxRows))
        {
            var ghost = new ChangesSlideGhost(StashTossSnapshot.Capture(source.Row, new Rect(source.Row.RenderSize)), source.Bounds);
            flights.Add(new ChangesSlideFlight(source.Move, ghost));
            Children.Add(ghost.Element);
        }

        ClipTo(viewport);
    }

    private void Land()
    {
        if (flights.Count == 0 || list is null || frames is null)
        {
            return;
        }

        // The list lays its new rows out now, so a row a ghost lands on is hidden before it is ever drawn.
        list.UpdateLayout();
        Aim();

        if (flights.Count == 0)
        {
            return;
        }

        lastFrame = null;
        frames.Start(Advance);
        list.LayoutUpdated += OnLayoutUpdated;
        tracksLayout = true;
    }

    private void Aim()
    {
        if (list is null || ChangesSlideRows.ViewportIn(list, this) is not { } viewport)
        {
            Cancel();
            return;
        }

        ClipTo(viewport);

        foreach (ChangesSlideFlight flight in flights)
        {
            flight.Aim(ChangesSlideRows.RowOf(list, flight.Move.To), viewport, this);
        }
    }

    private void ClipTo(Rect viewport)
    {
        if (viewport == clipped)
        {
            return;
        }

        var clip = new RectangleGeometry(viewport);
        clip.Freeze();
        Clip = clip;
        clipped = viewport;
    }

    private void StopTrackingLayout()
    {
        if (!tracksLayout)
        {
            return;
        }

        if (list is not null)
        {
            list.LayoutUpdated -= OnLayoutUpdated;
        }

        tracksLayout = false;
    }

    private void Guard(Action step)
    {
        try
        {
            step();
        }
        catch (Exception fault) when (!StashTossFaults.IsCritical(fault))
        {
            Fail(fault);
        }
    }

    // A fault ends every slide, so the list is never left with a hidden row or a ghost that nothing moves.
    private void Fail(Exception fault)
    {
        slide?.ReportFault(fault);
        Cancel();
    }
}
