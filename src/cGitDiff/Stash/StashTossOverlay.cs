using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using cGitDiff.Themes;

namespace cGitDiff.Stash;

/// <summary>The layer above the window where the rows of a stash wait under a cover while git works, then crumple into a ball and fly into the bin.</summary>
public sealed class StashTossOverlay : Canvas
{
    private readonly List<StashTossWaitView> waits = [];
    private readonly List<StashTossFlightView> flights = [];
    private StashToss? toss;
    private IStashTossFrames? frames;
    private StashTossBinController? controller;
    private IStashTossBin? bin;
    private TimeSpan? lastFrame;

    public StashTossOverlay()
    {
        IsHitTestVisible = false;
        Focusable = false;
    }

    internal int ActiveFlights => flights.Count;

    internal IReadOnlyList<StashTossFlightView> Flights => flights;

    internal int ActiveWaits => waits.Count;

    internal IReadOnlyList<StashTossWaitView> Waits => waits;

    internal bool IsAttached => toss is not null;

    internal StashToss? Toss => toss;

    /// <summary>Starts listening to the stash of the window; a second call replaces the first.</summary>
    internal void Attach(StashToss source, IStashTossFrames frameSource)
    {
        Detach();
        toss = source;
        frames = frameSource;
        controller = new StashTossBinController(source, () => bin);
        source.Started += OnStarted;
    }

    /// <summary>Stops listening and removes every cover, ball, handler and frame callback; safe to call twice.</summary>
    public void Detach()
    {
        if (toss is not null)
        {
            toss.Started -= OnStarted;
        }

        controller?.Dispose();
        controller = null;

        foreach (StashTossWaitView view in waits)
        {
            view.Dispose();
        }

        foreach (StashTossFlightView view in flights)
        {
            view.Dispose();
        }

        waits.Clear();
        flights.Clear();
        Children.Clear();
        StopFrames();
        frames = null;
        toss = null;
        bin = null;
    }

    /// <summary>Steps every wait and flight to the given time of the frame source; a flight counts a long gap as one short frame.</summary>
    internal void Advance(TimeSpan now)
    {
        double seconds = lastFrame is { } last ? Math.Max(0, (now - last).TotalSeconds) : 0;
        lastFrame = now;

        for (int index = waits.Count - 1; index >= 0; index--)
        {
            if (!StepWait(waits[index], seconds))
            {
                RemoveWait(index);
            }
        }

        for (int index = flights.Count - 1; index >= 0; index--)
        {
            if (!StepFlight(flights[index], seconds))
            {
                Remove(index);
            }
        }

        if (flights.Count == 0 && waits.Count == 0)
        {
            StopFrames();
        }
    }

    private void OnStarted(object? sender, StashTossFlight flight)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => StartSafely(flight));
            return;
        }

        Start(flight);
    }

    // The toss reports a fault of Started per handler, so only a start queued to the UI thread needs its own guard.
    private void StartSafely(StashTossFlight flight)
    {
        try
        {
            Start(flight);
        }
        catch (Exception fault) when (!StashTossFaults.IsCritical(fault))
        {
            toss?.ReportFault(fault);
        }
    }

    private bool StepFlight(StashTossFlightView view, double seconds)
    {
        try
        {
            return view.Advance(seconds);
        }
        catch (Exception fault) when (!StashTossFaults.IsCritical(fault))
        {
            // A fault in a frame ends that flight instead of reaching the dispatcher.
            toss?.ReportFault(fault);
            return false;
        }
    }

    private bool StepWait(StashTossWaitView view, double seconds)
    {
        try
        {
            if (view.Advance(seconds).HasFlag(StashTossWaitStep.Tossed))
            {
                Launch(view);
            }

            return !view.IsDone;
        }
        catch (Exception fault) when (!StashTossFaults.IsCritical(fault))
        {
            // A fault of the cover or the launch ends that wait and never reaches the stash.
            toss?.ReportFault(fault);
            return false;
        }
    }

    // The rows are photographed now, because the list drops them as soon as git is done.
    private void Start(StashTossFlight flight)
    {
        if (toss is null || frames is null || flight.IsDone || ActualWidth <= 0)
        {
            return;
        }

        bool animates = MotionScope.GetAnimationsOn(this);
        DependencyObject root = TopOfTree();
        bin ??= StashTossTreeSearch.Find<IStashTossBin>(root);
        IReadOnlyList<StashTossTile> tiles = Photograph(root, flight.Request);

        if (!animates && tiles.Count == 0)
        {
            return;
        }

        // The frames come first, so a source that cannot start leaves no cover behind that nothing would ever remove.
        EnsureFramesRunning(frames);
        DropPendingWaits();
        waits.Add(new StashTossWaitView(flight, tiles, this, animates));
    }

    private IReadOnlyList<StashTossTile> Photograph(DependencyObject root, StashTossRequest request)
    {
        IReadOnlyList<StashTossSourceRow> rows = StashTossTreeSearch.Find<IStashTossRowSource>(root)?.VisibleRows(request, StashTossMotion.MaxRows) ?? [];

        try
        {
            return [.. rows.Select(row => StashTossTile.Of(row, this))];
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            // A row that cannot be photographed must not cost the stash its icon animation.
            toss?.ReportFault(error);
            return [];
        }
    }

    // A new stash takes the window over, so one still waiting for git leaves without its cover or its toss.
    private void DropPendingWaits()
    {
        for (int index = waits.Count - 1; index >= 0; index--)
        {
            if (waits[index].Flight.Outcome == StashTossOutcome.Pending)
            {
                RemoveWait(index);
            }
        }
    }

    // Under reduced motion, or without a bin to aim at, the stash ends with its cover and nothing flies.
    private void Launch(StashTossWaitView wait)
    {
        if (!MotionScope.GetAnimationsOn(this) || bin?.MouthIn(this) is not { IsEmpty: false } mouth)
        {
            return;
        }

        StashTossFlightView view = wait.Launch(mouth);
        flights.Add(view);
        Children.Add(view.Root);
    }

    private void EnsureFramesRunning(IStashTossFrames source)
    {
        if (source.IsRunning)
        {
            return;
        }

        lastFrame = null;
        source.Start(Advance);
    }

    private void Remove(int index)
    {
        StashTossFlightView view = flights[index];
        flights.RemoveAt(index);
        Children.Remove(view.Root);
        view.Dispose();
    }

    private void RemoveWait(int index)
    {
        StashTossWaitView view = waits[index];
        waits.RemoveAt(index);
        view.Dispose();
    }

    private void StopFrames()
    {
        frames?.Stop();
        lastFrame = null;
    }

    private DependencyObject TopOfTree()
    {
        DependencyObject top = this;

        while (VisualTreeHelper.GetParent(top) is { } parent)
        {
            top = parent;
        }

        return top;
    }
}

/// <summary>Finds the first element of a visual tree that is a given kind of thing, for the bin and the list the toss talks to.</summary>
internal static class StashTossTreeSearch
{
    public static T? Find<T>(DependencyObject root)
        where T : class
    {
        if (root is T found)
        {
            return found;
        }

        int count = VisualTreeHelper.GetChildrenCount(root);

        for (int index = 0; index < count; index++)
        {
            if (Find<T>(VisualTreeHelper.GetChild(root, index)) is { } inner)
            {
                return inner;
            }
        }

        return null;
    }
}
