using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.History;

/// <summary>The tooltip of the newest commit and the camera that follows it, and the pure arithmetic behind the follow.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalReplayViewModelFollowTests
{
    private const int ShortLength = 7;
    private const int FollowFrames = 300;
    private const int SuspendedFrames = 250;
    private const int TooltipCommits = 20;
    private const int DenseCommits = 3000;
    private const int MaxDenseFrames = 2000;
    private const int DenseShown = 1000;
    private const double NarrowWidth = 300;
    private const double TallHeight = 600;
    private const double FollowZoom = 3;
    private const double Tolerance = 1e-6;
    private static readonly TimeSpan TooltipInterval = TimeSpan.FromMilliseconds(150);

    private readonly WpfAppFixture wpf;

    public HistoryGlobalReplayViewModelFollowTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public void A_node_inside_the_band_needs_no_pan_and_one_outside_is_pulled_to_its_edge()
    {
        (double insideX, double insideY) = HistoryGlobalReplayFollow.Needed(400, 400, 1000, 800);
        (double leftX, _) = HistoryGlobalReplayFollow.Needed(10, 400, 1000, 800);
        (double rightX, _) = HistoryGlobalReplayFollow.Needed(990, 400, 1000, 800);
        (_, double topY) = HistoryGlobalReplayFollow.Needed(400, 20, 1000, 800);
        (_, double bottomY) = HistoryGlobalReplayFollow.Needed(400, 790, 1000, 800);

        Assert.Equal(0, insideX);
        Assert.Equal(0, insideY);
        Assert.Equal(HistoryGlobalReplayFollow.MarginSide - 10, leftX, Tolerance);
        Assert.Equal(1000 - HistoryGlobalReplayFollow.MarginSide - 990, rightX, Tolerance);
        Assert.Equal(HistoryGlobalReplayFollow.MarginTop - 20, topY, Tolerance);
        Assert.Equal(800 - HistoryGlobalReplayFollow.MarginBottom - 790, bottomY, Tolerance);
    }

    [Fact]
    public void The_margins_shrink_with_a_small_window_so_the_band_never_inverts()
    {
        (double x, double y) = HistoryGlobalReplayFollow.Needed(100, 100, 100, 100);

        Assert.True(Math.Abs(x) < 100);
        Assert.True(Math.Abs(y) < 100);
    }

    [Fact]
    public void The_eased_share_grows_with_the_frame_length_and_never_reaches_one()
    {
        double frame = HistoryGlobalReplayFollow.Share(TimeSpan.FromMilliseconds(16));
        double longer = HistoryGlobalReplayFollow.Share(TimeSpan.FromMilliseconds(160));

        Assert.InRange(frame, 0.01, 0.3);
        Assert.True(longer > frame);
        Assert.True(longer < 1);
        Assert.Equal(0, HistoryGlobalReplayFollow.Share(TimeSpan.Zero));
    }

    [Fact]
    public void A_far_node_is_caught_up_to_the_max_lag_in_one_frame_and_a_near_one_is_eased()
    {
        TimeSpan frame = TimeSpan.FromMilliseconds(16);

        Assert.Equal(1000 - HistoryGlobalReplayFollow.MaxLagPixels, HistoryGlobalReplayFollow.Step(1000, frame), Tolerance);
        Assert.Equal(-(1000 - HistoryGlobalReplayFollow.MaxLagPixels), HistoryGlobalReplayFollow.Step(-1000, frame), Tolerance);
        Assert.Equal(10 * HistoryGlobalReplayFollow.Share(frame), HistoryGlobalReplayFollow.Step(10, frame), Tolerance);
        Assert.Equal(0, HistoryGlobalReplayFollow.Step(0, frame));
        Assert.True(HistoryGlobalReplayFollow.MaxLagPixels < HistoryGlobalReplayFollow.MarginSide, "A node at the max lag still sits inside the window.");
    }

    [Theory]
    [InlineData(HistoryGlobalReplaySpeed.WeekPerSecond)]
    [InlineData(HistoryGlobalReplaySpeed.YearPerSecond)]
    public Task The_newest_node_and_its_tooltip_stay_in_view_on_every_frame_of_a_dense_replay(HistoryGlobalReplaySpeed speed) => wpf.RunAsync(async () =>
    {
        using TempRepo repo = TempRepo.Init();
        repo.ImportGeneratedHistory(DenseCommits);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = speed;
        HistoryGlobalViewModel model = host.Model;
        int frames = 0;

        while (host.Replay.IsPlaying && frames < MaxDenseFrames)
        {
            time.ElapseFrames(1);
            frames++;

            if (!host.Replay.IsPlaying || model.Reveal!.Value.Count == 0)
            {
                continue;
            }

            (double x, double y) = WorldOf(model, model.Reveal!.Value);
            Assert.InRange(model.Camera.ScreenX(x), 0, model.Camera.ViewWidth);
            Assert.InRange(model.Camera.ScreenY(y), 0, model.Camera.ViewHeight);
            Assert.NotNull(model.Tooltip);
        }

        Assert.False(host.Replay.IsPlaying, "The dense replay should reach its end.");
        Assert.True(model.Reveal!.Value.Count > DenseShown, "The replay should have shown the dense history.");
        (double lastX, double lastY) = WorldOf(model, model.Reveal!.Value);
        Assert.Equal(model.Reveal!.Value.Plan.Count, model.Reveal!.Value.Count);
        Assert.InRange(model.Camera.ScreenX(lastX), 0, model.Camera.ViewWidth);
        Assert.InRange(model.Camera.ScreenY(lastY), 0, model.Camera.ViewHeight);
    });

    [Fact]
    public Task Pausing_shows_the_newest_commit_at_once_and_stepping_back_to_nothing_clears_the_tooltip() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(TooltipCommits);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        HistoryGlobalViewModel model = host.Model;
        time.ElapseFrames(1);
        string first = model.Tooltip!.Title;
        time.ElapseFrames(5);

        Assert.Equal(first, model.Tooltip!.Title);

        host.Replay.PlayPauseCommand.Execute(null);

        Assert.Equal(NewestIdOf(model, model.Reveal!.Value), model.Tooltip!.Title);

        host.Replay.Step(-1000);

        Assert.Null(model.Tooltip);
        Assert.Equal(0, model.Reveal!.Value.Count);

        host.Replay.Step(1);

        Assert.Equal(NewestIdOf(model, model.Reveal!.Value), model.Tooltip!.Title);
    });

    [Fact]
    public Task The_last_seek_inside_the_throttle_window_wins_and_a_tooltip_never_keeps_an_unrevealed_commit() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(TooltipCommits);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        HistoryGlobalViewModel model = host.Model;
        time.ElapseFrames(1);

        host.Replay.Seek(0.9);
        host.Replay.Seek(0.3);

        Assert.True(host.Replay.IsPlaying);
        Assert.Equal(NewestIdOf(model, model.Reveal!.Value), model.Tooltip!.Title);

        host.Replay.Seek(0.8);
        host.Replay.Seek(0.1);
        host.Replay.Seek(0.2);

        Assert.Equal(NewestIdOf(model, model.Reveal!.Value), model.Tooltip!.Title);
    });

    [Fact]
    public Task Three_quick_steps_after_a_pause_and_two_quick_seeks_each_end_on_the_tooltip_of_the_newest_commit() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(TooltipCommits);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        HistoryGlobalViewModel model = host.Model;
        time.ElapseFrames(1);
        host.Replay.PlayPauseCommand.Execute(null);
        time.Elapse(TimeSpan.FromSeconds(1));

        host.Replay.Step(1);
        host.Replay.Step(1);
        host.Replay.Step(1);

        Assert.Equal(NewestIdOf(model, model.Reveal!.Value), model.Tooltip!.Title);

        host.Replay.PlayPauseCommand.Execute(null);
        host.Replay.Seek(0.3);
        time.Elapse(TimeSpan.FromMilliseconds(20));
        host.Replay.Seek(0.6);

        Assert.Equal(NewestIdOf(model, model.Reveal!.Value), model.Tooltip!.Title);
    });

    [Fact]
    public Task A_row_the_map_stops_showing_mid_replay_is_skipped_for_the_tooltip_and_the_follow() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(6);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        host.Inner.Status.Changes = 2;
        await host.LoadAsync();
        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Model.Layout!.Uncommitted.Count == 2);
        await host.EnterAsync();
        HistoryGlobalViewModel model = host.Model;
        HistoryGlobalReplayPlan plan = model.Reveal!.Value.Plan;
        int last = plan.RowAt(plan.Count - 1);
        Assert.Equal(HistoryGlobalNodeClass.Uncommitted, model.Layout!.Describe(last)!.Class);

        model.ApplyReveal(new HistoryGlobalReveal(plan, plan.Count));
        model.UpdateReplayFrame(TimeSpan.Zero, false);

        Assert.Equal("Uncommitted changes", model.Tooltip!.Message);

        model.Layout.SetUncommitted(HistoryGlobalUncommitted.None);
        model.UpdateReplayFrame(TimeSpan.Zero, false);

        Assert.Equal(model.Layout.Describe(plan.RowAt(plan.Count - 2))!.Id.ToShortString(ShortLength), model.Tooltip!.Title);
    });

    [Fact]
    public Task A_clean_worktree_leaves_its_hidden_row_out_of_the_replay_and_the_count() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(6);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        await host.EnterAsync();
        HistoryGlobalReplayPlan plan = host.Model.Reveal!.Value.Plan;

        Assert.Equal(host.Model.Layout!.RowCount - 1, plan.Count);
        Assert.Equal(plan.Count, host.Replay.Total);

        host.Replay.Seek(1);

        Assert.EndsWith($"{plan.Count:N0} / {plan.Count:N0} commits", host.Replay.PositionText, StringComparison.Ordinal);
    });

    [Fact]
    public Task The_tooltip_shows_the_newest_commit_and_changes_at_most_every_150_milliseconds() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(TooltipCommits);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        HistoryGlobalViewModel model = host.Model;
        var shown = new List<string>();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HistoryGlobalViewModel.Tooltip) && model.Tooltip is { } tooltip)
            {
                shown.Add(tooltip.Title);
            }
        };

        time.ElapseFrames(1);

        HistoryGlobalReveal first = model.Reveal!.Value;
        Assert.Equal(NewestIdOf(model, first), model.Tooltip!.Title);
        Assert.Equal(model.Camera.ScreenX(WorldOf(model, first).X), model.TooltipX, Tolerance);

        while (time.GetElapsedTime(0) < TooltipInterval - HistoryGlobalReplayViewModel.TickInterval)
        {
            time.ElapseFrames(1);
        }

        Assert.True(model.Reveal!.Value.Count > first.Count, "The replay should have moved on.");
        Assert.Single(shown);
        Assert.Equal(model.Camera.ScreenX(WorldOf(model, model.Reveal!.Value).X), model.TooltipX, Tolerance);

        time.ElapseFrames(2);

        HistoryGlobalReveal later = model.Reveal!.Value;
        Assert.Equal(NewestIdOf(model, later), model.Tooltip!.Title);
        Assert.Equal(2, shown.Count);
    });

    [Fact]
    public Task The_tooltip_goes_with_the_end_of_the_replay_and_with_the_quit() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(6);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        time.ElapseFrames(1);

        Assert.NotNull(host.Model.Tooltip);

        host.Replay.Seek(1);

        Assert.Null(host.Model.Tooltip);

        host.Replay.Seek(0.5);
        host.Replay.Quit();

        Assert.Null(host.Model.Tooltip);
    });

    [Fact]
    public Task A_hover_miss_keeps_the_newest_commit_tooltip_while_playing_and_hover_works_as_usual_while_paused() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(TooltipCommits);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        HistoryGlobalViewModel model = host.Model;
        time.ElapseFrames(1);
        string shown = model.Tooltip!.Title;
        time.ElapseFrames(2);
        int older = model.Reveal!.Value.Plan.RowAt(0);

        model.HideTooltip();
        model.ShowTooltip(new HistoryGlobalHit(HistoryGlobalHitKind.Node, older, null));

        Assert.Equal(shown, model.Tooltip!.Title);

        host.Replay.PlayPauseCommand.Execute(null);
        model.ShowTooltip(new HistoryGlobalHit(HistoryGlobalHitKind.Node, older, null));

        Assert.Equal(model.Layout!.Describe(older)!.Id.ToShortString(ShortLength), model.Tooltip!.Title);

        model.HideTooltip();

        Assert.Null(model.Tooltip);
    });

    [Fact]
    public Task The_camera_follows_the_newest_node_until_a_manual_move_and_follows_again_after_play() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Spaced(12, TimeSpan.FromHours(1));
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        HistoryGlobalViewModel model = host.Model;
        model.Camera.SetViewport(NarrowWidth, TallHeight);
        model.Camera.ZoomAt(FollowZoom, NarrowWidth / 2, TallHeight / 2);
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        time.ElapseFrames(1);
        double zoom = model.Camera.Zoom;

        bool followed = Run(time, model, FollowFrames);

        Assert.True(followed, "The camera should pan to keep the newest node in view.");
        Assert.Equal(zoom, model.Camera.Zoom);

        model.MarkUserMoved();
        double parked = model.Camera.OffsetX;
        bool movedWhileSuspended = Run(time, model, SuspendedFrames);

        Assert.False(movedWhileSuspended, "A manual move should stop the follow.");
        Assert.Equal(parked, model.Camera.OffsetX);

        host.Replay.PlayPauseCommand.Execute(null);
        host.Replay.PlayPauseCommand.Execute(null);
        bool followedAgain = Run(time, model, FollowFrames);

        Assert.True(followedAgain, "Play should make the camera follow again.");
    });

    [Fact]
    public Task Refocus_during_a_replay_centres_the_newest_node_and_the_zoom_buttons_stop_the_follow() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Spaced(12, TimeSpan.FromHours(1));
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        HistoryGlobalViewModel model = host.Model;
        await host.EnterAsync();
        host.Replay.Seek(0.5);
        host.Replay.PlayPauseCommand.Execute(null);
        HistoryGlobalReveal reveal = model.Reveal!.Value;
        (double x, double y) = WorldOf(model, reveal);

        model.ZoomInCommand.Execute(null);
        model.RefocusCommand.Execute(null);

        Assert.Equal(x, model.Camera.WorldX(model.Camera.ViewWidth / 2), Tolerance);
        Assert.Equal(y, model.Camera.WorldY(model.Camera.ViewHeight / 2), Tolerance);
        Assert.Equal(reveal.Count, model.Reveal!.Value.Count);
        Assert.Empty(host.Host.Calls);
    });

    private static bool Run(HistoryGlobalReplayFakeTime time, HistoryGlobalViewModel model, int frames)
    {
        double start = model.Camera.OffsetX;
        bool moved = false;

        for (int frame = 0; frame < frames && !moved && model.Replay.IsPlaying; frame++)
        {
            time.ElapseFrames(1);
            moved = model.Camera.OffsetX != start;
        }

        return moved;
    }

    private static string NewestIdOf(HistoryGlobalViewModel model, HistoryGlobalReveal reveal)
    {
        int row = reveal.Plan.RowAt(reveal.Count - 1);
        return model.Layout!.Describe(row)!.Id.ToShortString(ShortLength);
    }

    private static (double X, double Y) WorldOf(HistoryGlobalViewModel model, HistoryGlobalReveal reveal)
    {
        model.Layout!.TryGetPosition(reveal.Plan.RowAt(reveal.Count - 1), out double x, out double y);
        return (x, y);
    }
}
