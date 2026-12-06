using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Changes;

namespace cGitDiff.Tests.Stash;

/// <summary>The animation never stops or changes a stash: a fault of it is reported loudly and the stash goes on.</summary>
[Collection(WpfCollection.Name)]
public sealed class StashTossFaultTests : IDisposable
{
    private readonly WpfAppFixture wpf;

    public StashTossFaultTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public async Task A_flight_starter_that_throws_does_not_stop_the_stash_and_the_fault_is_reported()
    {
        var faults = new StashTossFaultRecorder();
        var toss = new StashToss(faults);
        bool otherStarterRan = false;
        toss.Started += (_, _) => throw new InvalidOperationException("the overlay broke");
        toss.Started += (_, _) => otherStarterRan = true;
        using var kit = new StashTossTestKit(null, toss);

        await kit.Operations.StashAllAsync();

        Assert.Single(kit.Host.Stash.Pushes);
        Assert.Single(kit.Host.Stash.Entries);
        StashTossFlight flight = Assert.Single(kit.Flights);
        Assert.Equal(StashTossOutcome.Succeeded, flight.Outcome);
        Assert.True(otherStarterRan, "A fault of one handler must not stop the others.");
        Exception fault = Assert.Single(faults.Reported);
        Assert.Equal("the overlay broke", fault.Message);
        Assert.Empty(kit.Host.Dialogs.Errors);
        Assert.Contains(kit.Host.Toasts.ActionToasts, toast => toast.Text == "Changes stashed.");
    }

    [Fact]
    public async Task A_fault_of_another_kind_than_an_invalid_operation_is_contained_and_reported_too()
    {
        var faults = new StashTossFaultRecorder();
        var toss = new StashToss(faults);
        toss.Started += (_, _) => throw new COMException("the picture could not be drawn");
        using var kit = new StashTossTestKit(null, toss);

        await kit.Operations.StashPathsAsync([ChangesEntries.Unstaged("a.txt")]);

        Assert.Single(kit.Host.Stash.Pushes);
        Assert.IsType<COMException>(Assert.Single(faults.Reported));
    }

    [Theory]
    [InlineData(typeof(OutOfMemoryException))]
    [InlineData(typeof(InsufficientExecutionStackException))]
    [InlineData(typeof(SEHException))]
    public async Task A_critical_fault_is_not_absorbed_by_the_animation_and_reaches_the_runtime(Type kind)
    {
        var critical = (Exception)Activator.CreateInstance(kind)!;
        var faults = new StashTossFaultRecorder();
        var toss = new StashToss(faults);
        toss.Started += (_, _) => throw critical;
        using var kit = new StashTossTestKit(null, toss);

        Exception thrown = await Assert.ThrowsAnyAsync<Exception>(() => kit.Operations.StashAllAsync());

        Assert.Same(critical, thrown);
        Assert.Empty(faults.Reported);
        Assert.Empty(kit.Host.Stash.Pushes);
    }

    [Fact]
    public void A_critical_fault_of_the_outcome_or_a_flight_event_propagates_too()
    {
        var toss = new StashToss(new StashTossFaultRecorder());
        StashTossFlight flight = toss.Begin(new StashTossRequest(StashTossScope.All, []));
        flight.OutcomeSettled += (_, _) => throw new OutOfMemoryException();

        Assert.Throws<OutOfMemoryException>(() => flight.Succeed());
    }

    [Theory]
    [InlineData(typeof(OutOfMemoryException))]
    [InlineData(typeof(InsufficientExecutionStackException))]
    [InlineData(typeof(SEHException))]
    [InlineData(typeof(AccessViolationException))]
    public void The_critical_faults_are_named_in_one_place(Type kind)
    {
        Assert.True(StashTossFaults.IsCritical((Exception)Activator.CreateInstance(kind)!));
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(COMException))]
    [InlineData(typeof(IOException))]
    public void An_ordinary_fault_is_not_critical(Type kind)
    {
        Assert.False(StashTossFaults.IsCritical((Exception)Activator.CreateInstance(kind)!));
    }

    [Fact]
    public void A_handler_of_the_outcome_that_throws_is_reported_and_the_outcome_still_settles()
    {
        var faults = new StashTossFaultRecorder();
        var toss = new StashToss(faults);
        StashTossFlight flight = toss.Begin(new StashTossRequest(StashTossScope.All, []));
        flight.OutcomeSettled += (_, _) => throw new InvalidOperationException("the view broke");

        flight.Succeed();

        Assert.Equal(StashTossOutcome.Succeeded, flight.Outcome);
        Assert.Single(faults.Reported);
    }

    [Fact]
    public void A_handler_of_take_off_and_landing_that_throws_does_not_unbalance_the_count()
    {
        var faults = new StashTossFaultRecorder();
        var toss = new StashToss(faults);
        toss.TookOff += (_, _) => throw new InvalidOperationException("the lid broke");
        toss.Landed += (_, _) => throw new InvalidOperationException("the shake broke");
        StashTossFlight flight = toss.Begin(new StashTossRequest(StashTossScope.All, []));

        flight.TakeOff();

        Assert.Equal(1, toss.AirborneCount);

        flight.Succeed();
        flight.Land();

        Assert.Equal(0, toss.AirborneCount);
        Assert.True(flight.IsDone);
        Assert.Equal(2, faults.Reported.Count);
    }

    [Fact]
    public Task A_row_that_cannot_be_photographed_is_reported_and_the_flight_goes_on_without_a_ball() => wpf.RunAsync(() =>
    {
        var harness = new StashTossOverlayHarness(2);
        harness.Rows.Stray = new Border { Width = 10, Height = 10 };

        StashTossFlight flight = harness.Begin(StashTossScope.All);

        Exception fault = Assert.Single(harness.Faults.Reported);
        Assert.True(fault is InvalidOperationException or ArgumentException);
        Assert.Empty(Assert.Single(harness.Overlay.Waits).Tiles);

        flight.Succeed();
        harness.Frames.Step(StashTossOverlayHarness.Frame);

        Assert.Equal(1, harness.Overlay.ActiveFlights);
        Assert.Null(harness.Overlay.Flights[0].Ball);
        Assert.Single(harness.Faults.Reported);
    });
}
