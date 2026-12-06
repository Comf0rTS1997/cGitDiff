using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Stash;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Stash;

/// <summary>Frames whose source cannot start, to make the start of a flight fail.</summary>
internal sealed class StashTossThrowingFrames : IStashTossFrames
{
    public bool IsRunning => false;

    public void Start(Action<TimeSpan> onFrame)
    {
        throw new InvalidOperationException("the frame source failed");
    }

    public void Stop()
    {
    }
}

/// <summary>The guards of the overlay: a fault in a frame, a cover or a launch ends only that stash's animation, and a fault in a start queued from another thread never reaches the dispatcher.</summary>
[Collection(WpfCollection.Name)]
public sealed class StashTossGuardTests : IDisposable
{
    private const double LimitSeconds = 4;
    private const double CoverSeconds = 0.5;
    private const string BrokenRadiusKey = "RRadius";
    private const string BrokenRadius = "not a corner radius";

    private readonly WpfAppFixture wpf;

    public StashTossGuardTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task A_fault_in_a_frame_ends_that_flight_is_reported_and_the_overlay_serves_the_next_one() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        StashTossFlight first = harness.Tossed(StashTossScope.All);
        var transforms = (TransformGroup)harness.Overlay.Flights[0].Tiles[0].Element.RenderTransform;
        transforms.Children[0].Freeze();

        harness.Frames.Step(StashTossOverlayHarness.Frame);

        Assert.Equal(0, harness.Overlay.ActiveFlights);
        Assert.Empty(harness.Overlay.Children);
        Assert.True(first.IsDone);
        Assert.False(harness.Frames.IsRunning);
        Assert.IsType<InvalidOperationException>(Assert.Single(harness.Faults.Reported));

        StashTossFlight second = harness.Tossed(StashTossScope.All);
        harness.StepUntil(() => harness.Overlay.ActiveFlights == 0, LimitSeconds);

        Assert.True(second.IsDone);
        Assert.Equal(StashTossOutcome.Succeeded, second.Outcome);
        Assert.Equal(["open", "close+shake"], harness.Bin.Calls);
        Assert.Single(harness.Faults.Reported);
    });

    [Fact]
    public Task A_fault_while_laying_the_cover_ends_that_wait_is_reported_and_the_overlay_serves_the_next_stash() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        harness.Overlay.Resources[BrokenRadiusKey] = BrokenRadius;
        StashTossFlight first = harness.Begin(StashTossScope.All);

        harness.Step(CoverSeconds);

        Assert.Equal(0, harness.Overlay.ActiveWaits);
        Assert.Empty(harness.Overlay.Children);
        Assert.True(first.IsDone);
        Assert.False(harness.Frames.IsRunning);
        Assert.IsType<InvalidCastException>(Assert.Single(harness.Faults.Reported));

        first.Succeed();
        harness.Overlay.Resources.Remove(BrokenRadiusKey);
        StashTossFlight second = harness.Begin(StashTossScope.All);
        harness.Step(CoverSeconds);
        second.Succeed();
        harness.StepUntil(() => harness.Overlay.ActiveFlights == 0 && harness.Overlay.ActiveWaits == 0, LimitSeconds);

        Assert.True(second.IsDone);
        Assert.Equal(["open", "close+shake"], harness.Bin.Calls);
        Assert.Single(harness.Faults.Reported);
    });

    [Fact]
    public Task A_fault_while_launching_the_toss_ends_that_stash_is_reported_and_never_reaches_the_dispatcher() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(3);
        StashTossFlight flight = harness.Begin(StashTossScope.All);
        var transforms = (TransformGroup)harness.Overlay.Waits[0].Tiles[0].Element.RenderTransform;
        transforms.Children[0].Freeze();

        flight.Succeed();
        harness.Frames.Step(StashTossOverlayHarness.Frame);

        Assert.Equal(0, harness.Overlay.ActiveWaits);
        Assert.Equal(0, harness.Overlay.ActiveFlights);
        Assert.Empty(harness.Overlay.Children);
        Assert.True(flight.IsDone);
        Assert.Equal(0, harness.Toss.AirborneCount);
        Assert.False(harness.Frames.IsRunning);
        Assert.IsType<InvalidOperationException>(Assert.Single(harness.Faults.Reported));
        Assert.Empty(harness.Bin.Calls);
    });

    [Fact]
    public Task A_start_queued_from_another_thread_that_throws_is_reported_and_never_reaches_the_dispatcher() => wpf.RunAsync(async () =>
    {
        var harness = new StashTossOverlayHarness(3);
        harness.Overlay.Attach(harness.Toss, new StashTossThrowingFrames());

        await Task.Run(() => harness.Begin(StashTossScope.All));
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);

        Assert.Empty(wpf.TakeUnhandledExceptions());
        Exception fault = Assert.Single(harness.Faults.Reported);
        Assert.Equal("the frame source failed", fault.Message);
        Assert.Equal(0, harness.Overlay.ActiveFlights);
        Assert.Empty(harness.Overlay.Children);
    });
}
