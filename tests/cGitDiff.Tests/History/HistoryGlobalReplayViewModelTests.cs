using System.Diagnostics;
using System.Globalization;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Palette;
using cGitDiff.Tests.App;
using cGitDiff.Toasts;

namespace cGitDiff.Tests.History;

/// <summary>The replay state machine and its clock: opening, playing frame by frame, seeking, ending and restarting.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalReplayViewModelTests
{
    private const int FramesToFinishMinutes = 60;
    private const int FramesPerCommitAtHourSpeed = 70;
    private const int QuietFrameLimit = 40;
    private const int MaxFrames = 5000;
    private const double Half = 0.5;
    private const double TenthOfTheSpan = 0.1;
    private static readonly TimeSpan UiFreezeLimit = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan SlowBuild = TimeSpan.FromMilliseconds(400);

    private readonly WpfAppFixture wpf;

    public HistoryGlobalReplayViewModelTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task Opening_the_replay_builds_the_plan_off_the_ui_thread_and_starts_playing_at_the_default_speed() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(12);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        int uiThread = Environment.CurrentManagedThreadId;
        int buildThread = uiThread;
        host.Replay.PlanBuilder = (layout, token) =>
        {
            buildThread = Environment.CurrentManagedThreadId;
            return HistoryGlobalReplayPlan.Build(layout, token);
        };

        host.Replay.ToggleCommand.Execute(null);

        Assert.Equal(HistoryGlobalReplayState.Preparing, host.Replay.State);
        Assert.True(host.Model.IsReplaying);
        Assert.Null(host.Model.Reveal);
        Assert.False(host.Replay.PlayPauseCommand.CanExecute(null));

        await host.Replay.EnterTask;

        HistoryGlobalReveal reveal = host.Model.Reveal!.Value;
        Assert.NotEqual(uiThread, buildThread);
        Assert.Equal(HistoryGlobalReplayState.Playing, host.Replay.State);
        Assert.Equal(0, reveal.Count);
        Assert.True(reveal.Plan.Count > 0 && reveal.Plan.Count <= host.Model.Layout!.RowCount);
        Assert.Equal(reveal.Plan.Count, host.Replay.Total);
        Assert.Equal(HistoryGlobalReplayClock.DefaultSpeed(reveal.Plan.EndSeconds - reveal.Plan.StartSeconds), host.Replay.Speed);
        Assert.Equal(1, time.ActiveTimers);
    });

    [Fact]
    public Task The_button_asks_to_quit_while_open_and_says_why_it_is_disabled_while_the_map_is_not_ready() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(4);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        int changes = 0;
        host.Replay.ToggleCommand.CanExecuteChanged += (_, _) => changes++;

        Assert.False(host.Replay.ToggleCommand.CanExecute(null));
        Assert.Equal(HistoryGlobalReplayViewModel.EmptyReason, host.Replay.ButtonToolTip);

        host.Model.IsLoading = true;
        Assert.False(host.Replay.ToggleCommand.CanExecute(null));
        Assert.Equal(HistoryGlobalReplayViewModel.LoadingReason, host.Replay.ButtonToolTip);

        host.Model.LoadError = "no access";
        Assert.Equal(HistoryGlobalReplayViewModel.ErrorReason, host.Replay.ButtonToolTip);
        host.Model.LoadError = null;
        host.Model.IsLoading = false;
        await host.LoadAsync();

        Assert.True(host.Replay.ToggleCommand.CanExecute(null));
        Assert.Equal(HistoryGlobalReplayViewModel.ReplayName, host.Replay.ButtonToolTip);
        Assert.Equal(HistoryGlobalReplayViewModel.ReplayName, host.Replay.ButtonName);
        Assert.True(changes > 0, "The button should be told when the map became ready.");

        await host.EnterAsync();

        Assert.Equal(HistoryGlobalReplayViewModel.QuitName, host.Replay.ButtonToolTip);
        Assert.Equal(HistoryGlobalReplayViewModel.QuitName, host.Replay.ButtonName);

        host.Model.IsEmpty = true;
        Assert.True(host.Replay.ToggleCommand.CanExecute(null), "An open replay can always be quit.");
    });

    [Fact]
    public Task Entering_does_not_hold_the_ui_thread_while_the_plan_is_built() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(4);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        host.Replay.PlanBuilder = (layout, token) =>
        {
            Thread.Sleep(SlowBuild);
            return HistoryGlobalReplayPlan.Build(layout, token);
        };

        long start = Stopwatch.GetTimestamp();
        host.Replay.ToggleCommand.Execute(null);
        TimeSpan held = Stopwatch.GetElapsedTime(start);

        Assert.True(held < UiFreezeLimit, $"Opening the replay held the UI thread for {held.TotalMilliseconds:0} ms.");
        await host.Replay.EnterTask;
        Assert.True(host.Replay.IsPlaying);
    });

    [Fact]
    public Task A_second_replay_of_the_same_map_reuses_the_plan() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(4);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        int builds = 0;
        host.Replay.PlanBuilder = (layout, token) =>
        {
            builds++;
            return HistoryGlobalReplayPlan.Build(layout, token);
        };

        await host.EnterAsync();
        host.Replay.Quit();
        await host.EnterAsync();

        Assert.Equal(1, builds);
    });

    [Fact]
    public Task Frames_reveal_the_commits_in_plan_order_until_the_end_stops_the_clock_on_the_full_map() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(12);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        int previous = 0;
        int frames = 0;

        while (host.Replay.IsPlaying && frames < FramesToFinishMinutes)
        {
            time.ElapseFrames(1);
            frames++;
            Assert.True(host.Replay.Count >= previous, "The count of revealed commits never goes down while playing.");
            Assert.Equal(host.Replay.Count, host.Model.Reveal!.Value.Count);
            previous = host.Replay.Count;
        }

        Assert.Equal(HistoryGlobalReplayState.Ended, host.Replay.State);
        Assert.Equal(host.Replay.Total, host.Model.Reveal!.Value.Count);
        Assert.Equal(1.0, host.Replay.Position);
        Assert.Equal(0, time.ActiveTimers);
        Assert.True(host.Replay.IsOpen);
        string endDate = DateTimeOffset.FromUnixTimeSeconds(host.Model.Reveal!.Value.Plan.EndSeconds).ToString("d", CultureInfo.CurrentCulture);
        Assert.Equal($"{endDate} · {host.Replay.Total:N0} / {host.Replay.Total:N0} commits", host.Replay.PositionText);
    });

    [Fact]
    public void The_position_text_puts_a_dot_between_the_date_and_the_counts_and_groups_the_thousands_by_culture()
    {
        var american = new CultureInfo("en-US");
        var german = new CultureInfo("de-DE");

        Assert.Equal("1/2/2024 · 1,204 / 98,880 commits", HistoryGlobalReplayViewModel.FormatPosition("1/2/2024", 1204, 98880, american));
        Assert.Equal("1/2/2024 · 1.204 / 98.880 commits", HistoryGlobalReplayViewModel.FormatPosition("1/2/2024", 1204, 98880, german));
        Assert.Equal("1/2/2024 · 6 / 18 commits", HistoryGlobalReplayViewModel.FormatPosition("1/2/2024", 6, 18, american));
    }

    [Fact]
    public Task A_quiet_stretch_is_skipped_so_the_next_commit_comes_within_a_second_of_playing() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.WithQuietStretch();
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        int frames = 0;

        while (host.Replay.Count < 2 && frames < MaxFrames)
        {
            time.ElapseFrames(1);
            frames++;
        }

        int quiet = 0;

        while (host.Replay.Count < 3 && quiet < MaxFrames)
        {
            time.ElapseFrames(1);
            quiet++;
        }

        Assert.Equal(3, host.Replay.Count);
        Assert.True(quiet < QuietFrameLimit, $"Ten quiet days took {quiet} frames to cross.");
    });

    [Fact]
    public Task A_long_stall_of_the_ui_thread_does_not_make_the_replay_leap() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Spaced(12, TimeSpan.FromHours(1));
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;

        time.Elapse(TimeSpan.FromSeconds(30));

        Assert.True(host.Replay.IsPlaying);
        Assert.True(host.Replay.Count <= 2, $"A stall of thirty seconds revealed {host.Replay.Count} commits.");
    });

    [Fact]
    public Task Seeking_while_playing_keeps_playing_and_the_end_stops_it() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(12);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        HistoryGlobalReplayPlan plan = host.Model.Reveal!.Value.Plan;
        long middle = plan.StartSeconds + (long)Math.Round(Half * (plan.EndSeconds - plan.StartSeconds));

        host.Replay.Position = Half;

        Assert.Equal(HistoryGlobalReplayState.Playing, host.Replay.State);
        Assert.Equal(plan.CountAt(middle), host.Model.Reveal!.Value.Count);
        Assert.Equal(Half, host.Replay.Position);
        Assert.Equal(1, time.ActiveTimers);

        host.Replay.Seek(1);

        Assert.Equal(HistoryGlobalReplayState.Ended, host.Replay.State);
        Assert.Equal(plan.Count, host.Model.Reveal!.Value.Count);
        Assert.Equal(0, time.ActiveTimers);

        host.Replay.Seek(TenthOfTheSpan);

        Assert.Equal(HistoryGlobalReplayState.Paused, host.Replay.State);
        Assert.Equal(0, time.ActiveTimers);
        Assert.True(host.Model.Reveal!.Value.Count < plan.Count);
    });

    [Fact]
    public Task The_arrow_keys_step_one_commit_and_pause_and_page_keys_step_a_tenth_of_the_span() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(12);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Seek(Half);
        int before = host.Model.Reveal!.Value.Count;

        host.Replay.Step(1);

        Assert.Equal(HistoryGlobalReplayState.Paused, host.Replay.State);
        Assert.Equal(before + 1, host.Model.Reveal!.Value.Count);
        Assert.Equal(0, time.ActiveTimers);

        host.Replay.Step(-1);
        host.Replay.Step(-1);

        Assert.Equal(before - 1, host.Model.Reveal!.Value.Count);

        host.Replay.Step(-1000);

        Assert.Equal(0, host.Model.Reveal!.Value.Count);

        host.Replay.Seek(Half);
        host.Replay.PageStep(1);

        Assert.Equal(Half + TenthOfTheSpan, host.Replay.Position, 1e-9);

        host.Replay.Step(1000);

        Assert.Equal(HistoryGlobalReplayState.Ended, host.Replay.State);
        Assert.Equal(host.Replay.Total, host.Model.Reveal!.Value.Count);
    });

    [Fact]
    public Task Play_after_the_end_restarts_from_the_beginning_and_pause_and_resume_keep_the_place() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(12);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        time.ElapseFrames(5);
        int paused = host.Replay.Count;

        host.Replay.PlayPauseCommand.Execute(null);
        time.ElapseFrames(5);

        Assert.Equal(HistoryGlobalReplayState.Paused, host.Replay.State);
        Assert.Equal(paused, host.Replay.Count);
        Assert.Equal(0, time.ActiveTimers);

        host.Replay.PlayPauseCommand.Execute(null);
        time.ElapseFrames(FramesToFinishMinutes);

        Assert.Equal(HistoryGlobalReplayState.Ended, host.Replay.State);

        host.Replay.PlayPauseCommand.Execute(null);

        Assert.Equal(HistoryGlobalReplayState.Playing, host.Replay.State);
        Assert.Equal(0, host.Model.Reveal!.Value.Count);
        Assert.Equal(0.0, host.Replay.Position);
        Assert.Equal(1, time.ActiveTimers);

        time.ElapseFrames(3);

        Assert.True(host.Replay.Count > 0);
    });

    [Fact]
    public Task Changing_the_speed_keeps_the_position_and_makes_the_next_frames_cover_more() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Spaced(12, TimeSpan.FromHours(1));
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        time.ElapseFrames(FramesPerCommitAtHourSpeed);
        int count = host.Replay.Count;
        double position = host.Replay.Position;

        host.Replay.Speed = HistoryGlobalReplaySpeed.WeekPerSecond;

        Assert.Equal(count, host.Replay.Count);
        Assert.Equal(position, host.Replay.Position);

        time.ElapseFrames(1);

        Assert.True(host.Replay.Count > count, "A faster speed should cover more history in a frame.");
    });

    [Fact]
    public Task While_the_thumb_is_held_the_clock_stands_still() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Spaced(12, TimeSpan.FromHours(1));
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.WeekPerSecond;

        host.Replay.BeginScrub();
        time.ElapseFrames(10);

        Assert.Equal(0, host.Replay.Count);

        host.Replay.EndScrub();
        time.ElapseFrames(1);

        Assert.True(host.Replay.Count > 0);
        Assert.True(host.Replay.IsPlaying);
    });

    [Fact]
    public Task A_build_that_fails_closes_the_control_leaves_the_full_map_and_tells_the_user() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(4);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        host.Replay.PlanBuilder = (_, _) => throw new InvalidOperationException("the rows are out of order");

        host.Replay.ToggleCommand.Execute(null);
        await host.Replay.EnterTask;

        Assert.Equal(HistoryGlobalReplayState.Closed, host.Replay.State);
        Assert.False(host.Model.IsReplaying);
        Assert.Null(host.Model.Reveal);
        Assert.Contains(host.Inner.Toasts.Toasts, toast => toast.Kind == ToastKind.Warning && toast.Text.Contains("the rows are out of order", StringComparison.Ordinal));
    });

    [Fact]
    public Task Quitting_while_the_plan_is_being_built_cancels_it_without_a_message() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(4);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Replay.PlanBuilder = (_, token) =>
        {
            started.TrySetResult();
            token.WaitHandle.WaitOne();
            token.ThrowIfCancellationRequested();
            throw new InvalidOperationException("The build should have been cancelled.");
        };

        host.Replay.ToggleCommand.Execute(null);
        await started.Task;
        host.Replay.Quit();
        await host.Replay.EnterTask;

        Assert.Equal(HistoryGlobalReplayState.Closed, host.Replay.State);
        Assert.Null(host.Model.Reveal);
        Assert.Empty(host.Inner.Toasts.Toasts);
    });

    [Fact]
    public Task The_palette_command_toggles_the_replay_on_the_global_view_only() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(4);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        var source = new HistoryPaletteSource(host.Inner.Navigator, host.Inner.Actions);
        PaletteCommand command = source.GetCommands().Single(candidate => candidate.Id == "history.global.replay");

        Assert.False(command.CheckAvailable());

        host.Inner.Model.GlobalContent = host.Model;
        host.Inner.Model.ViewKind = HistoryViewKind.Global;
        host.Inner.Navigator.CurrentPage = host.Inner.Model;

        Assert.True(command.CheckAvailable());
        Assert.Equal("Replay the Global history", command.Title);

        command.Command.Execute(null);
        await host.Replay.EnterTask;

        Assert.True(host.Replay.IsPlaying);

        command.Command.Execute(null);

        Assert.Equal(HistoryGlobalReplayState.Closed, host.Replay.State);

        host.Inner.Model.ViewKind = HistoryViewKind.Graph;

        Assert.False(command.CheckAvailable());
    });
}
