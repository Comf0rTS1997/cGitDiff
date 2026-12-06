using System.Windows;
using System.Windows.Input;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.History;

/// <summary>An arrow key on the map does nothing in a replay, so it must not stop the camera from following the newest node.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalReplayRenderKeyTests
{
    private const int Commits = 12;
    private const int FollowFrames = 300;
    private const double NarrowWidth = 300;
    private const double TallHeight = 600;
    private const double FollowZoom = 3;
    private readonly WpfAppFixture wpf;

    public HistoryGlobalReplayRenderKeyTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task An_arrow_key_during_a_playing_replay_leaves_the_follow_running() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Spaced(Commits, TimeSpan.FromHours(1));
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        HistoryGlobalViewModel model = host.Model;
        HistoryGlobalCanvas canvas = Lay(model);
        model.Camera.SetViewport(NarrowWidth, TallHeight);
        model.Camera.ZoomAt(FollowZoom, NarrowWidth / 2, TallHeight / 2);
        await host.EnterAsync();
        host.Replay.Speed = HistoryGlobalReplaySpeed.HourPerSecond;
        time.ElapseFrames(1);

        bool handled = canvas.HandleKey(Key.Left);
        bool followed = Run(time, model);

        Assert.True(handled);
        Assert.True(followed, "An arrow key that does nothing in a replay stopped the camera from following the newest node.");
    });

    [Fact]
    public Task An_arrow_key_outside_a_replay_still_moves_the_selection_to_a_neighbour() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Spaced(Commits, TimeSpan.FromHours(1));
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();
        HistoryGlobalViewModel model = host.Model;
        HistoryGlobalCanvas canvas = Lay(model);

        bool handled = canvas.HandleKey(Key.Left);

        Assert.True(handled);
        Assert.NotEqual(HistoryGlobalViewModel.NoRow, model.SelectedRow);
    });

    [Fact]
    public Task A_key_the_map_does_not_use_is_not_handled() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Spaced(Commits, TimeSpan.FromHours(1));
        var time = new HistoryGlobalReplayFakeTime();
        using var host = new HistoryGlobalReplayTestHost(repo, time);
        await host.LoadAsync();

        bool handled = Lay(host.Model).HandleKey(Key.A);

        Assert.False(handled);
    });

    private static HistoryGlobalCanvas Lay(HistoryGlobalViewModel model)
    {
        var canvas = new HistoryGlobalCanvas { Model = model };
        canvas.Measure(new Size(NarrowWidth, TallHeight));
        canvas.Arrange(new Rect(0, 0, NarrowWidth, TallHeight));
        return canvas;
    }

    private static bool Run(HistoryGlobalReplayFakeTime time, HistoryGlobalViewModel model)
    {
        double start = model.Camera.OffsetX;
        bool moved = false;

        for (int frame = 0; frame < FollowFrames && !moved && model.Replay.IsPlaying; frame++)
        {
            time.ElapseFrames(1);
            moved = model.Camera.OffsetX != start;
        }

        return moved;
    }
}
