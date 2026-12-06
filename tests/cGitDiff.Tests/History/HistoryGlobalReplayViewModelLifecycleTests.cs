using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.History;

/// <summary>What a replay does to the rest of the map: it hides the selection, swallows commit actions, and gives everything back when it quits.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalReplayViewModelLifecycleTests
{
    private const double SavedZoom = 2;
    private const double Tolerance = 1e-6;
    private const string RetargetTag = "replay-retarget";

    private readonly WpfAppFixture wpf;

    public HistoryGlobalReplayViewModelLifecycleTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task During_a_replay_the_selection_is_hidden_commit_actions_do_nothing_and_quitting_brings_the_selection_back() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(6);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        HistoryGlobalViewModel model = host.Model;
        int head = model.Layout!.HeadRow;
        model.Select(head);
        var raised = new List<string>();
        model.SelectionChanged += (_, _) => raised.Add("selection");
        await host.EnterAsync();
        var node = new HistoryGlobalHit(HistoryGlobalHitKind.Node, head, null);
        host.Host.IsDetailsOpen = false;

        model.Click(node, false);
        model.Click(node, true);
        model.DoubleClick(node);
        model.Select(head);
        model.MoveSelection(HistoryGlobalDirection.Older);
        model.FocusRow(head);

        Assert.Equal(HistoryGlobalViewModel.NoRow, model.SelectedRow);
        Assert.Equal(HistoryGlobalViewModel.NoRow, model.ComparedRow);
        Assert.Empty(model.BuildMenu(node));
        Assert.Empty(host.Host.Calls);
        Assert.False(host.Host.IsDetailsOpen);
        Assert.Contains("selection", raised);

        raised.Clear();
        host.Replay.Quit();

        Assert.Equal(head, model.SelectedRow);
        Assert.Contains("selection", raised);
    });

    [Fact]
    public Task Only_revealed_commits_can_be_hit_while_the_replay_plays() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(6);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        HistoryGlobalViewModel model = host.Model;
        int head = model.Layout!.HeadRow;
        await host.EnterAsync();

        Assert.Equal(HistoryGlobalHitKind.None, HitOf(model, head).Kind);

        host.Replay.Seek(1);

        Assert.Equal(HistoryGlobalHitKind.Node, HitOf(model, head).Kind);

        host.Replay.Quit();

        Assert.Equal(HistoryGlobalHitKind.Node, HitOf(model, head).Kind);
    });

    [Fact]
    public Task Quitting_puts_the_camera_back_where_it_was_and_a_fitted_map_stays_fitted() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(6);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        HistoryGlobalCamera camera = host.Model.Camera;
        camera.CenterOn(100, 40, SavedZoom);
        (double centerX, double centerY) = CenterOf(camera);
        await host.EnterAsync();
        host.Replay.Seek(0.5);
        camera.PanBy(300, 120);

        host.Replay.Quit();

        Assert.Equal(SavedZoom, camera.Zoom, Tolerance);
        Assert.Equal(centerX, CenterOf(camera).X, Tolerance);
        Assert.Equal(centerY, CenterOf(camera).Y, Tolerance);
        Assert.Null(host.Model.Reveal);
        Assert.False(host.Model.IsReplaying);

        camera.Fit();
        await host.EnterAsync();
        host.Replay.Quit();

        Assert.True(camera.IsFit);
    });

    [Fact]
    public Task A_reload_of_the_map_quits_the_replay() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(6);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();

        await host.Model.ReloadAsync();

        Assert.Equal(HistoryGlobalReplayState.Closed, host.Replay.State);
        Assert.Null(host.Model.Reveal);
        Assert.Equal(0, time.ActiveTimers);
        Assert.True(host.Replay.ToggleCommand.CanExecute(null), "The reloaded map can be replayed again.");
    });

    [Fact]
    public Task Leaving_the_page_and_disposing_the_model_quit_the_replay_and_stop_its_timer() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(6);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();

        host.Model.Deactivate();

        Assert.Equal(HistoryGlobalReplayState.Closed, host.Replay.State);
        Assert.Null(host.Model.Reveal);
        Assert.Equal(0, time.ActiveTimers);

        var other = new HistoryGlobalReplayFakeTime();
        using TempRepo second = HistoryGlobalReplayRepos.Minutes(4);
        var disposed = new HistoryGlobalReplayTestHost(second, other);

        try
        {
            await disposed.LoadAsync();
            await disposed.EnterAsync();
            disposed.Model.Dispose();

            Assert.Equal(0, other.ActiveTimers);
        }
        finally
        {
            disposed.Inner.Dispose();
        }
    });

    [Fact]
    public Task A_retarget_that_only_recolours_the_map_keeps_the_replay_running() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(6);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        time.ElapseFrames(2);
        int head = host.Model.Layout!.HeadRow;
        repo.Git("tag", RetargetTag);

        host.Inner.Workspace.RequestRefresh(RepoChangeFlags.Refs);
        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Model.Layout!.Describe(head)!.Pills.Any(pill => pill.Text == RetargetTag));

        Assert.Equal(HistoryGlobalReplayState.Playing, host.Replay.State);
        Assert.NotNull(host.Model.Reveal);
        Assert.Equal(1, time.ActiveTimers);
    });

    [Fact]
    public Task The_open_state_is_announced_once_when_the_replay_opens_and_once_when_it_quits() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(6);
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        int announced = 0;
        host.Replay.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HistoryGlobalReplayViewModel.IsOpen))
            {
                announced++;
            }
        };

        await host.EnterAsync();
        host.Replay.PlayPauseCommand.Execute(null);
        host.Replay.PlayPauseCommand.Execute(null);
        host.Replay.Seek(1);
        host.Replay.PlayPauseCommand.Execute(null);

        Assert.Equal(1, announced);

        host.Replay.Quit();

        Assert.Equal(2, announced);
    });

    [Fact]
    public Task Quitting_in_the_middle_of_a_scrub_does_not_freeze_the_next_replay() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Spaced(12, TimeSpan.FromHours(1));
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.BeginScrub();

        host.Replay.Quit();
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.WeekPerSecond;
        time.ElapseFrames(2);

        Assert.True(host.Replay.Count > 0, "The new replay should advance although the old thumb was never released.");
    });

    [Fact]
    public Task A_replay_after_the_uncommitted_row_appeared_plans_it_and_reveals_it_at_the_end() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(6);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        await host.EnterAsync();
        int clean = host.Replay.Total;
        host.Replay.Quit();

        await ChangeWorktreeAsync(host, 2);
        await host.EnterAsync();
        host.Replay.Seek(1);

        HistoryGlobalReveal reveal = host.Model.Reveal!.Value;
        Assert.Equal(clean + 1, host.Replay.Total);
        Assert.Equal(reveal.Plan.Count, reveal.Count);
        Assert.True(HasUncommittedRow(host.Model, reveal.Plan), "The uncommitted row should be in the plan and revealed at the end.");
    });

    [Fact]
    public Task A_replay_after_the_uncommitted_row_went_leaves_it_out_of_the_plan() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(6);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        host.Inner.Status.Changes = 2;
        await host.LoadAsync();
        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Model.Layout!.Uncommitted.Count == 2);
        await host.EnterAsync();
        int dirty = host.Replay.Total;
        Assert.True(HasUncommittedRow(host.Model, host.Model.Reveal!.Value.Plan));
        host.Replay.Quit();

        await ChangeWorktreeAsync(host, 0);
        await host.EnterAsync();

        Assert.Equal(dirty - 1, host.Replay.Total);
        Assert.False(HasUncommittedRow(host.Model, host.Model.Reveal!.Value.Plan), "A clean worktree has no uncommitted row in the plan.");
    });

    private static async Task ChangeWorktreeAsync(HistoryGlobalReplayTestHost host, int changes)
    {
        host.Inner.Status.Changes = changes;
        host.Inner.Workspace.RequestRefresh(RepoChangeFlags.WorkingTree);
        await HistoryGlobalTestHost.WaitUntilAsync(() => host.Model.Layout!.Uncommitted.Count == changes);
    }

    private static bool HasUncommittedRow(HistoryGlobalViewModel model, HistoryGlobalReplayPlan plan)
    {
        return Enumerable.Range(0, plan.Count).Any(rank => model.Layout!.Describe(plan.RowAt(rank))!.Class == HistoryGlobalNodeClass.Uncommitted);
    }

    private static HistoryGlobalHit HitOf(HistoryGlobalViewModel model, int row)
    {
        model.Layout!.TryGetPosition(row, out double x, out double y);
        return model.HitTest(model.Camera.ScreenX(x), model.Camera.ScreenY(y));
    }

    private static (double X, double Y) CenterOf(HistoryGlobalCamera camera)
    {
        return (camera.WorldX(camera.ViewWidth / 2), camera.WorldY(camera.ViewHeight / 2));
    }
}
