using System.Windows;
using System.Windows.Media;
using cGitDiff.Changes;
using cGitDiff.Core.Stash;
using cGitDiff.Stash;
using cGitDiff.Tests.Changes;

namespace cGitDiff.Tests.Stash;

/// <summary>Records what the bin was asked to do, in order.</summary>
public sealed class StashTossFakeBin : IStashTossBin
{
    public List<string> Calls { get; } = [];

    public Rect MouthIn(Visual space)
    {
        return new Rect(0, 0, 10, 1);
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

/// <summary>The toss service of a window: the flight of a stash from its start to its landing or its failure, and the lid that follows it.</summary>
public sealed class StashTossServiceTests : IDisposable
{
    private static readonly IReadOnlyList<string> NoPaths = [];

    private readonly StashTossTestKit kit = new();

    public void Dispose()
    {
        kit.Dispose();
    }

    private static List<string> Record(StashToss toss)
    {
        var events = new List<string>();
        toss.Started += (_, _) => events.Add("started");
        toss.TookOff += (_, _) => events.Add("tookOff");
        toss.Landed += (_, _) => events.Add("landed");
        toss.Aborted += (_, _) => events.Add("aborted");
        return events;
    }

    [Fact]
    public void A_push_of_paths_is_a_toss_of_those_paths()
    {
        var request = StashTossRequest.Of(new StashPushRequest(null, true, false, false, ["a.txt", "b.txt"]));

        Assert.Equal(StashTossScope.Paths, request.Scope);
        Assert.Equal(["a.txt", "b.txt"], request.Paths.ToArray());
    }

    [Theory]
    [InlineData(true, false, false, StashTossScope.All)]
    [InlineData(true, true, false, StashTossScope.Unstaged)]
    [InlineData(false, false, true, StashTossScope.Staged)]
    public void A_push_of_the_whole_tree_is_a_toss_of_the_group_it_takes(bool includeUntracked, bool keepIndex, bool stagedOnly, StashTossScope scope)
    {
        var request = StashTossRequest.Of(new StashPushRequest(null, includeUntracked, keepIndex, stagedOnly, NoPaths));

        Assert.Equal(scope, request.Scope);
        Assert.Empty(request.Paths);
    }

    [Fact]
    public void Beginning_a_flight_announces_it_and_a_success_is_not_undone_by_a_late_failure()
    {
        var toss = new StashToss();
        var events = Record(toss);

        var flight = toss.Begin(new StashTossRequest(StashTossScope.All, NoPaths));
        flight.Succeed();
        flight.Fail();

        Assert.Equal(["started"], events);
        Assert.Equal(StashTossOutcome.Succeeded, flight.Outcome);
    }

    [Fact]
    public void A_flight_settles_once_and_tells_its_view()
    {
        var toss = new StashToss();
        var flight = toss.Begin(new StashTossRequest(StashTossScope.All, NoPaths));
        int settled = 0;
        flight.OutcomeSettled += (_, _) => settled++;

        flight.Fail();
        flight.Succeed();

        Assert.Equal(1, settled);
        Assert.Equal(StashTossOutcome.Failed, flight.Outcome);
    }

    [Fact]
    public void Taking_off_and_landing_count_the_balls_in_the_air()
    {
        var toss = new StashToss();
        var events = Record(toss);
        var first = toss.Begin(new StashTossRequest(StashTossScope.All, NoPaths));
        var second = toss.Begin(new StashTossRequest(StashTossScope.All, NoPaths));

        first.TakeOff();
        second.TakeOff();
        second.TakeOff();

        Assert.Equal(2, toss.AirborneCount);

        first.Succeed();
        first.Land();
        first.Land();

        Assert.Equal(1, toss.AirborneCount);
        Assert.Equal(["started", "started", "tookOff", "tookOff", "landed"], events);
    }

    [Fact]
    public void A_stash_that_fails_in_the_air_ends_without_a_landing()
    {
        var toss = new StashToss();
        var events = Record(toss);
        var flight = toss.Begin(new StashTossRequest(StashTossScope.All, NoPaths));
        flight.TakeOff();

        flight.Fail();
        flight.Land();

        Assert.Equal(0, toss.AirborneCount);
        Assert.True(flight.IsDone);
        Assert.Equal(["started", "tookOff", "aborted"], events);
    }

    [Fact]
    public void A_stash_that_fails_before_its_ball_takes_off_tells_the_bin_nothing()
    {
        var toss = new StashToss();
        var events = Record(toss);
        var flight = toss.Begin(new StashTossRequest(StashTossScope.All, NoPaths));

        flight.Fail();
        flight.TakeOff();

        Assert.Equal(0, toss.AirborneCount);
        Assert.True(flight.IsDone);
        Assert.False(flight.IsAirborne);
        Assert.Equal(["started"], events);
    }

    [Fact]
    public void A_flight_the_view_drops_ends_without_a_landing()
    {
        var toss = new StashToss();
        var events = Record(toss);
        var flight = toss.Begin(new StashTossRequest(StashTossScope.All, NoPaths));
        flight.TakeOff();

        flight.Abandon();
        flight.Abandon();

        Assert.Equal(0, toss.AirborneCount);
        Assert.Equal(["started", "tookOff", "aborted"], events);
    }

    [Fact]
    public async Task Stashing_files_from_the_changes_menu_tosses_those_paths_and_the_flight_succeeds()
    {
        await kit.Operations.StashPathsAsync([ChangesEntries.Unstaged("a.txt"), ChangesEntries.Renamed("new.txt", "old.txt")]);

        StashTossFlight flight = Assert.Single(kit.Flights);
        Assert.Equal(StashTossScope.Paths, flight.Request.Scope);
        Assert.Equal(["a.txt", "new.txt", "old.txt"], flight.Request.Paths.ToArray());
        Assert.Equal(StashTossOutcome.Succeeded, flight.Outcome);
    }

    [Fact]
    public async Task Stashing_everything_from_the_commit_box_or_the_palette_tosses_the_whole_tree()
    {
        await kit.Operations.StashAllAsync();

        StashTossFlight flight = Assert.Single(kit.Flights);
        Assert.Equal(StashTossScope.All, flight.Request.Scope);
        Assert.Equal(StashTossOutcome.Succeeded, flight.Outcome);
    }

    [Fact]
    public async Task Stashing_the_unstaged_changes_tosses_the_unstaged_group()
    {
        await kit.Operations.StashUnstagedAsync();

        Assert.Equal(StashTossScope.Unstaged, Assert.Single(kit.Flights).Request.Scope);
    }

    [Fact]
    public async Task Stashing_the_staged_changes_tosses_the_staged_group()
    {
        kit.Host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Staged("a.txt"));

        await kit.Operations.StashStagedAsync();

        Assert.Equal(StashTossScope.Staged, Assert.Single(kit.Flights).Request.Scope);
    }

    [Fact]
    public async Task A_stash_refused_for_mixed_files_never_begins_a_flight()
    {
        kit.Host.Status.Status = ChangesEntries.Status("main", ChangesEntries.Both("a.txt"));

        await kit.Operations.StashStagedAsync();

        Assert.Empty(kit.Flights);
    }

    [Fact]
    public async Task The_stash_dialog_tosses_the_whole_tree()
    {
        await kit.Actions.StashChangesAsync();

        StashTossFlight flight = Assert.Single(kit.Flights);
        Assert.Equal(StashTossScope.All, flight.Request.Scope);
        Assert.Equal(StashTossOutcome.Succeeded, flight.Outcome);
    }

    [Fact]
    public async Task A_stash_dialog_that_is_cancelled_begins_no_flight()
    {
        kit.Host.Dialogs.CustomResult = false;

        await kit.Actions.StashChangesAsync();

        Assert.Empty(kit.Flights);
    }

    [Fact]
    public async Task Nothing_to_stash_fails_the_flight_and_keeps_the_existing_toast()
    {
        kit.Host.Stash.PushResult = false;

        await kit.Operations.StashAllAsync();

        StashTossFlight flight = Assert.Single(kit.Flights);
        Assert.Equal(StashTossOutcome.Failed, flight.Outcome);
        Assert.Contains(kit.Host.Toasts.Toasts, toast => toast.Text == "Nothing to stash.");
    }

    [Fact]
    public async Task A_git_error_fails_the_flight_and_runs_the_existing_error_path()
    {
        var gated = new StashTossGatedStashService();
        using var broken = new StashTossTestKit(gated);
        var stashing = broken.Operations.StashAllAsync();
        await gated.WaitForPushesAsync(1);
        gated.Break(_ => true);
        await stashing;

        Assert.Equal(StashTossOutcome.Failed, Assert.Single(broken.Flights).Outcome);
        Assert.Single(broken.Host.Dialogs.Errors);
    }

    [Fact]
    public async Task A_failed_stash_aborts_its_ball_while_the_error_dialog_is_still_open()
    {
        var gated = new StashTossGatedStashService();
        var dialogs = new StashTossGatedDialogs();
        using var broken = new StashTossTestKit(gated, dialogs);
        var events = Record(broken.Toss);

        var stashing = broken.Operations.StashAllAsync();
        await gated.WaitForPushesAsync(1);
        StashTossFlight flight = Assert.Single(broken.Flights);
        flight.TakeOff();
        gated.Break(_ => true);
        await dialogs.ErrorShown;

        Assert.False(stashing.IsCompleted, "The stash call still waits for the dialog.");
        Assert.Equal(StashTossOutcome.Failed, flight.Outcome);
        Assert.True(flight.IsDone);
        Assert.Equal(0, broken.Toss.AirborneCount);
        Assert.Equal(["started", "tookOff", "aborted"], events);

        dialogs.CloseError();
        await stashing;
    }

    [Fact]
    public async Task A_successful_stash_lands_without_waiting_for_the_toast_or_the_list()
    {
        var gated = new StashTossGatedStashService();
        using var quick = new StashTossTestKit(gated);

        var stashing = quick.Operations.StashAllAsync();
        await gated.WaitForPushesAsync(1);
        gated.Finish(_ => true, true);
        await stashing;

        Assert.Equal(StashTossOutcome.Succeeded, Assert.Single(quick.Flights).Outcome);
    }

    [Fact]
    public async Task Two_quick_stashes_each_get_their_own_flight()
    {
        var gated = new StashTossGatedStashService();
        using var quick = new StashTossTestKit(gated);

        var first = quick.Operations.StashAllAsync();
        var second = quick.Operations.StashPathsAsync([ChangesEntries.Unstaged("a.txt")]);
        await gated.WaitForPushesAsync(2);
        gated.Finish(request => request.Paths.Count > 0, false);
        gated.Finish(request => request.Paths.Count == 0, true);
        await Task.WhenAll(first, second);

        Assert.Equal(2, quick.Flights.Count);
        Assert.Equal(StashTossOutcome.Succeeded, quick.Flights[0].Outcome);
        Assert.Equal(StashTossOutcome.Failed, quick.Flights[1].Outcome);
    }

    [Fact]
    public async Task A_stash_still_running_has_a_flight_that_is_still_pending()
    {
        var gated = new StashTossGatedStashService();
        using var slow = new StashTossTestKit(gated);

        var stashing = slow.Operations.StashAllAsync();

        await gated.WaitForPushesAsync(1);

        Assert.Equal(StashTossOutcome.Pending, Assert.Single(slow.Flights).Outcome);

        gated.Finish(_ => true, true);
        await stashing;

        Assert.Equal(StashTossOutcome.Succeeded, slow.Flights[0].Outcome);
    }
}

/// <summary>The lid follows the balls in the air: open while any is flying, one shake per landing, and no shake for a failure.</summary>
public sealed class StashTossBinControllerTests
{
    private readonly StashToss toss = new();
    private readonly StashTossFakeBin bin = new();
    private readonly StashTossBinController controller;

    public StashTossBinControllerTests()
    {
        controller = new StashTossBinController(toss, () => bin);
    }

    private StashTossFlight Fly()
    {
        var flight = toss.Begin(new StashTossRequest(StashTossScope.All, []));
        flight.TakeOff();
        return flight;
    }

    [Fact]
    public void The_lid_opens_when_the_first_ball_takes_off_and_closes_with_a_shake_when_it_lands()
    {
        var flight = Fly();
        flight.Succeed();
        flight.Land();

        Assert.Equal(["open", "close+shake"], bin.Calls);
    }

    [Fact]
    public void The_lid_stays_open_while_any_ball_is_in_the_air_and_every_landing_shakes_once()
    {
        var first = Fly();
        var second = Fly();
        first.Succeed();
        second.Succeed();

        first.Land();
        second.Land();

        Assert.Equal(["open", "shake", "close+shake"], bin.Calls);
    }

    [Fact]
    public void A_failed_stash_closes_the_lid_without_a_shake()
    {
        var flight = Fly();

        flight.Fail();

        Assert.Equal(["open", "close"], bin.Calls);
    }

    [Fact]
    public void A_failure_while_another_ball_is_in_the_air_leaves_the_lid_open()
    {
        var first = Fly();
        var second = Fly();

        first.Fail();

        Assert.Equal(["open"], bin.Calls);

        second.Succeed();
        second.Land();

        Assert.Equal(["open", "close+shake"], bin.Calls);
    }

    [Fact]
    public void A_stash_that_fails_before_its_ball_is_in_the_air_does_not_touch_the_lid()
    {
        var flight = toss.Begin(new StashTossRequest(StashTossScope.All, []));

        flight.Fail();

        Assert.Empty(bin.Calls);
    }

    [Fact]
    public void A_disposed_controller_stops_following_the_balls()
    {
        controller.Dispose();

        var flight = Fly();
        flight.Succeed();
        flight.Land();

        Assert.Empty(bin.Calls);
    }

    [Fact]
    public void A_window_without_a_bin_lets_the_toss_go_on_quietly()
    {
        using var lonely = new StashTossBinController(toss, () => null);

        var flight = Fly();
        flight.Succeed();
        flight.Land();

        Assert.Equal(0, toss.AirborneCount);
    }
}

/// <summary>Which rows of the Changes list take part in a stash, decided from what the stash takes.</summary>
public sealed class StashTossRequestTests
{
    [Fact]
    public void A_push_without_untracked_files_says_so_in_every_scope()
    {
        Assert.False(StashTossRequest.Of(new StashPushRequest(null, false, false, false, [])).IncludeUntracked);
        Assert.False(StashTossRequest.Of(new StashPushRequest(null, false, true, false, [])).IncludeUntracked);
        Assert.False(StashTossRequest.Of(new StashPushRequest(null, false, false, false, ["a.txt"])).IncludeUntracked);
        Assert.True(StashTossRequest.Of(new StashPushRequest(null, true, false, false, [])).IncludeUntracked);
    }

    [Theory]
    [InlineData(StashTossScope.All, StashTossFileGroup.Unstaged, false, true)]
    [InlineData(StashTossScope.All, StashTossFileGroup.Staged, false, true)]
    [InlineData(StashTossScope.All, StashTossFileGroup.Conflicts, false, false)]
    [InlineData(StashTossScope.Unstaged, StashTossFileGroup.Unstaged, false, true)]
    [InlineData(StashTossScope.Unstaged, StashTossFileGroup.Staged, false, false)]
    [InlineData(StashTossScope.Staged, StashTossFileGroup.Staged, false, true)]
    [InlineData(StashTossScope.Staged, StashTossFileGroup.Unstaged, false, false)]
    [InlineData(StashTossScope.All, StashTossFileGroup.Unstaged, true, true)]
    public void A_row_takes_part_by_its_group_when_untracked_files_are_included(StashTossScope scope, StashTossFileGroup group, bool isUntracked, bool expected)
    {
        var request = new StashTossRequest(scope, [], true);

        Assert.Equal(expected, request.Takes(group, "a.txt", isUntracked));
    }

    [Theory]
    [InlineData(StashTossScope.All)]
    [InlineData(StashTossScope.Unstaged)]
    public void An_untracked_row_stays_put_when_the_stash_leaves_untracked_files_alone(StashTossScope scope)
    {
        var request = new StashTossRequest(scope, [], false);

        Assert.False(request.Takes(StashTossFileGroup.Unstaged, "new.txt", true));
        Assert.True(request.Takes(StashTossFileGroup.Unstaged, "tracked.txt", false));
    }

    [Fact]
    public void A_stash_of_paths_takes_the_rows_of_those_paths_in_any_group_but_never_a_conflict()
    {
        var request = new StashTossRequest(StashTossScope.Paths, ["a.txt", "dir/b.txt"], true);

        Assert.True(request.Takes(StashTossFileGroup.Staged, "a.txt", false));
        Assert.True(request.Takes(StashTossFileGroup.Unstaged, "a.txt", false));
        Assert.True(request.Takes(StashTossFileGroup.Unstaged, "dir/b.txt", false));
        Assert.False(request.Takes(StashTossFileGroup.Unstaged, "c.txt", false));
        Assert.False(request.Takes(StashTossFileGroup.Conflicts, "a.txt", false));
    }
}
