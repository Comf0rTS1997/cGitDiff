using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using cGitDiff.Stash;

namespace cGitDiff.Tests.Stash;

/// <summary>Frames that move only when the test says so, with a count of how often they were started.</summary>
internal sealed class StashTossManualFrames : IStashTossFrames
{
    private Action<TimeSpan>? onFrame;
    private TimeSpan now = TimeSpan.Zero;

    public int StartCount { get; private set; }

    public bool IsRunning => onFrame is not null;

    public void Start(Action<TimeSpan> onFrame)
    {
        this.onFrame = onFrame;
        StartCount++;
    }

    public void Stop()
    {
        onFrame = null;
    }

    public void Step(double seconds)
    {
        now += TimeSpan.FromSeconds(seconds);
        onFrame?.Invoke(now);
    }
}

/// <summary>A pane of file rows that hands out the rows it shows, and remembers what it was asked.</summary>
internal sealed class StashTossRowsPane : StackPanel, IStashTossRowSource
{
    public const double RowWidth = 300;
    public const double RowHeight = 30;
    public const double DpiBase = 96;

    public StashTossRowsPane(int rows)
    {
        for (int index = 0; index < rows; index++)
        {
            Children.Add(new Border
            {
                Width = RowWidth,
                Height = RowHeight,
                Background = Brushes.White,
                Child = new TextBlock { Text = $"src/file{index}.cs", VerticalAlignment = VerticalAlignment.Center },
            });
        }
    }

    public StashTossRequest? LastRequest { get; private set; }

    public int? LastMaximum { get; private set; }

    public bool ShowsRows { get; set; } = true;

    /// <summary>When set, every row is handed out clipped to this part, as a row half scrolled out of the list is.</summary>
    public Rect? Part { get; set; }

    /// <summary>A row that is in no window, which cannot be photographed or placed.</summary>
    public FrameworkElement? Stray { get; set; }

    public IReadOnlyList<StashTossSourceRow> VisibleRows(StashTossRequest request, int maximum)
    {
        LastRequest = request;
        LastMaximum = maximum;

        if (Stray is not null)
        {
            return [new StashTossSourceRow(Stray, new Rect(0, 0, Stray.Width, Stray.Height))];
        }

        return ShowsRows ? [.. Children.OfType<FrameworkElement>().Take(maximum).Select(row => new StashTossSourceRow(row, Part ?? new Rect(0, 0, row.ActualWidth, row.ActualHeight)))] : [];
    }
}

/// <summary>A stand-in for the stash icon that records what the lid was told to do.</summary>
internal sealed class StashTossBinPane : Border, IStashTossBin
{
    public const double PaneWidth = 28;
    public const double PaneHeight = 24;
    public const double MouthWidth = 8;
    public const double MouthInset = 4;

    public List<string> Calls { get; } = [];

    public Rect MouthIn(Visual space)
    {
        if (ActualWidth <= 0)
        {
            return Rect.Empty;
        }

        var local = new Rect((ActualWidth - MouthWidth) / 2, MouthInset, MouthWidth, 1);
        return TransformToVisual(space).TransformBounds(local);
    }

    public void OpenLid()
    {
        Calls.Add("open");
    }

    public void CloseLid(bool shake)
    {
        Calls.Add(shake ? "close+shake" : "close");
    }

    public void Shake()
    {
        Calls.Add("shake");
    }
}

/// <summary>A window's worth of layout around the overlay: rows on the left, the bin at the bottom right, the overlay over both, and frames the test steps by hand.</summary>
internal sealed class StashTossOverlayHarness
{
    public const double Width = 1000;
    public const double Height = 600;
    public const double Frame = 1.0 / 60;
    public const double RowsLeft = 40;
    public const double BinRightMargin = 40;
    public const double BinBottomMargin = 8;

    public StashTossOverlayHarness(int rows, double dpiScale, double rowsTop)
    {
        Rows = new StashTossRowsPane(rows) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(RowsLeft, rowsTop, 0, 0) };
        Bin = new StashTossBinPane
        {
            Width = StashTossBinPane.PaneWidth,
            Height = StashTossBinPane.PaneHeight,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, BinRightMargin, BinBottomMargin),
            Background = Brushes.Transparent,
        };

        Toss = new StashToss(Faults);
        Overlay = new StashTossOverlay();
        Root = new Grid { UseLayoutRounding = true };
        Root.Children.Add(Rows);
        Root.Children.Add(Bin);
        Root.Children.Add(Overlay);
        StashTossDpi.Apply(Root, dpiScale);
        Root.Measure(new Size(Width, Height));
        Root.Arrange(new Rect(0, 0, Width, Height));
        Root.UpdateLayout();
        Overlay.Attach(Toss, Frames);
    }

    public StashTossOverlayHarness(int rows)
        : this(rows, 1, 120)
    {
    }

    public Grid Root { get; }

    public StashTossRowsPane Rows { get; }

    public StashTossBinPane Bin { get; }

    public StashTossOverlay Overlay { get; }

    public StashTossFaultRecorder Faults { get; } = new();

    public StashToss Toss { get; }

    public StashTossManualFrames Frames { get; } = new();

    public StashTossFlight Begin(StashTossScope scope)
    {
        return Toss.Begin(new StashTossRequest(scope, []));
    }

    /// <summary>Begins a stash that git finishes at once and steps one frame, so its toss is under way.</summary>
    public StashTossFlight Tossed(StashTossScope scope)
    {
        StashTossFlight flight = Begin(scope);
        flight.Succeed();
        Frames.Step(Frame);
        return flight;
    }

    /// <summary>The covers in the overlay now.</summary>
    public IReadOnlyList<StashTossCover> Covers()
    {
        return [.. Overlay.Children.OfType<StashTossCover>()];
    }

    /// <summary>The union of the rows the pane shows, in the space of the overlay.</summary>
    public Rect RowsRect(int count)
    {
        Rect union = Rect.Empty;

        foreach (FrameworkElement row in Rows.Children.OfType<FrameworkElement>().Take(count))
        {
            union.Union(row.TransformToVisual(Overlay).TransformBounds(new Rect(0, 0, row.ActualWidth, row.ActualHeight)));
        }

        return union;
    }

    public void Step(double seconds)
    {
        for (double time = 0; time < seconds - 1e-9; time += Frame)
        {
            Frames.Step(Frame);
        }
    }

    public void StepUntil(Func<bool> done, double limitSeconds)
    {
        for (double time = 0; time < limitSeconds && !done(); time += Frame)
        {
            Frames.Step(Frame);
        }

        Assert.True(done(), "The animation did not reach the state the test waits for.");
    }
}
