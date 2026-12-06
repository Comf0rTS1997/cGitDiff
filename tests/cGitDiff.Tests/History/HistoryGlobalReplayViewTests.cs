using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Themes;

namespace cGitDiff.Tests.History;

/// <summary>The Replay button and its control on a real, laid-out, never-shown Global view: where they sit at three widths, what they say, and how they move.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryGlobalReplayViewTests
{
    private const double AnimationStep = 0.35;
    private static readonly TimeSpan AnimationLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(5);
    private static readonly double[] Widths = HistoryGlobalReplayViewKit.Widths;

    private readonly WpfAppFixture wpf;

    public HistoryGlobalReplayViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task The_button_and_its_tooltip_say_replay_or_quit_and_say_why_when_they_are_disabled() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(4);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        var view = new HistoryGlobalView { DataContext = host.Model };
        MotionScope.SetAnimationsOn(view, false);
        await HistoryGlobalReplayViewKit.LayOutAsync(view, Widths[1]);

        Assert.False(view.ReplayButton.IsEnabled);
        Assert.True(ToolTipService.GetShowOnDisabled(view.ReplayButton));
        Assert.Equal(HistoryGlobalReplayViewModel.EmptyReason, view.ReplayButton.ToolTip);

        host.Model.IsLoading = true;

        Assert.False(view.ReplayButton.IsEnabled);
        Assert.Equal(HistoryGlobalReplayViewModel.LoadingReason, view.ReplayButton.ToolTip);

        host.Model.IsLoading = false;
        await host.LoadAsync();
        await HistoryGlobalReplayViewKit.LayOutAsync(view, Widths[1]);

        Assert.True(view.ReplayButton.IsEnabled);
        Assert.Equal("Replay history", view.ReplayButton.ToolTip);
        Assert.Equal("Replay history", AutomationProperties.GetName(view.ReplayButton));

        await host.EnterAsync();
        await HistoryGlobalReplayViewKit.LayOutAsync(view, Widths[1]);

        Assert.Equal("Quit replay", view.ReplayButton.ToolTip);
        Assert.Equal("Quit replay", AutomationProperties.GetName(view.ReplayButton));
        Assert.Equal("Pause", AutomationProperties.GetName(view.ReplayPlayButton));

        host.Replay.PlayPauseCommand.Execute(null);

        Assert.Equal("Play", AutomationProperties.GetName(view.ReplayPlayButton));

        host.Replay.Quit();

        Assert.Equal("Replay history", AutomationProperties.GetName(view.ReplayButton));
    });

    [Fact]
    public Task Under_reduced_motion_the_control_and_the_icon_reach_their_end_state_at_once_in_both_directions() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(4);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        var view = new HistoryGlobalView { DataContext = host.Model };
        MotionScope.SetAnimationsOn(view, false);
        await HistoryGlobalReplayViewKit.LayOutAsync(view, Widths[2]);

        Assert.Equal(0, view.ReplayStrip.Reveal);
        Assert.Equal(Visibility.Collapsed, view.ReplayStrip.Visibility);
        Assert.Equal(1, view.ReplayGlyph.Opacity);
        Assert.Equal(0, view.QuitGlyph.Opacity);

        host.Replay.ToggleCommand.Execute(null);
        await HistoryGlobalReplayViewKit.LayOutAsync(view, Widths[2]);

        Assert.Equal(1, view.ReplayStrip.Reveal);
        Assert.Equal(Visibility.Visible, view.ReplayStrip.Visibility);
        Assert.Equal(1, view.ReplayControl.Opacity);
        Assert.Equal(0, view.ReplaySlide.X);
        Assert.Equal(0, view.ReplayGlyph.Opacity);
        Assert.Equal(1, view.QuitGlyph.Opacity);
        Assert.Equal(0, ((RotateTransform)((TransformGroup)view.QuitGlyph.RenderTransform).Children[1]).Angle);

        await host.Replay.EnterTask;
        host.Replay.Quit();
        await HistoryGlobalReplayViewKit.LayOutAsync(view, Widths[2]);

        Assert.Equal(0, view.ReplayStrip.Reveal);
        Assert.Equal(Visibility.Collapsed, view.ReplayStrip.Visibility);
        Assert.Equal(0, view.ReplayControl.Opacity);
        Assert.Equal(1, view.ReplayGlyph.Opacity);
        Assert.Equal(0, view.QuitGlyph.Opacity);
    });

    [Fact]
    public Task With_motion_the_control_slides_out_and_back_and_a_reversal_halfway_carries_on_from_the_value_it_has() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(4);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        var view = new HistoryGlobalView { DataContext = host.Model };
        await HistoryGlobalReplayViewKit.LayOutAsync(view, Widths[2]);

        host.Replay.ToggleCommand.Execute(null);
        await host.Replay.EnterTask;
        await WaitForAsync(() => view.ReplayStrip.Reveal is > 0 and < 1);
        double halfway = view.ReplayStrip.Reveal;

        Assert.Equal(Visibility.Visible, view.ReplayStrip.Visibility);

        host.Replay.Quit();

        Assert.True(view.ReplayStrip.Reveal <= halfway + AnimationStep, "The reversal should start from the value the slide had reached.");
        Assert.True(view.ReplayStrip.Reveal > 0, "The reversal should not jump to the closed state.");

        await WaitForAsync(() => view.ReplayStrip.Reveal <= 0);
        await WaitForAsync(() => view.ReplayGlyph.Opacity >= 1);

        Assert.Equal(Visibility.Collapsed, view.ReplayStrip.Visibility);
        Assert.Equal(0, view.QuitGlyph.Opacity);

        host.Replay.ToggleCommand.Execute(null);
        await host.Replay.EnterTask;
        await WaitForAsync(() => view.ReplayStrip.Reveal >= 1 && view.QuitGlyph.Opacity >= 1);

        Assert.Equal(0, view.ReplayGlyph.Opacity);
    });

    [Fact]
    public Task The_slide_and_the_icon_morph_are_eased_named_animations_that_start_from_where_they_are() => wpf.RunAsync(() =>
    {
        var view = new HistoryGlobalView();
        var open = (Storyboard)view.Resources["HistoryGlobalReplayOpen"];
        var close = (Storyboard)view.Resources["HistoryGlobalReplayClose"];
        var toQuit = (Storyboard)view.Resources["HistoryGlobalReplayToQuit"];
        var toReplay = (Storyboard)view.Resources["HistoryGlobalReplayToReplay"];
        var openDuration = (Duration)view.FindResource("HistoryGlobalReplayOpenDuration");
        var closeDuration = (Duration)view.FindResource("HistoryGlobalReplayCloseDuration");
        var morphDuration = (Duration)view.FindResource("HistoryGlobalReplayMorphDuration");

        Assert.Equal(TimeSpan.FromMilliseconds(250), openDuration.TimeSpan);
        Assert.Equal(TimeSpan.FromMilliseconds(200), closeDuration.TimeSpan);
        Assert.InRange(morphDuration.TimeSpan.TotalMilliseconds, 200, 300);

        Assert.Equal(["ReplayStrip.Reveal", "ReplaySlide.X", "ReplayControl.Opacity"], Targets(open));
        Assert.Equal(["ReplayStrip.Reveal", "ReplaySlide.X", "ReplayControl.Opacity"], Targets(close));
        Assert.All(Animations(open), animation => Assert.Equal(EasingMode.EaseOut, ((EasingFunctionBase)animation.EasingFunction!).EasingMode));
        Assert.All(Animations(close), animation => Assert.Equal(EasingMode.EaseIn, ((EasingFunctionBase)animation.EasingFunction!).EasingMode));
        Assert.All(Animations(open), animation => Assert.Equal(openDuration, animation.Duration));
        Assert.All(Animations(close), animation => Assert.Equal(closeDuration, animation.Duration));

        foreach (Storyboard morph in new[] { toQuit, toReplay })
        {
            Assert.Equal(8, Animations(morph).Count());
            Assert.All(Animations(morph), animation => Assert.Equal(EasingMode.EaseInOut, ((EasingFunctionBase)animation.EasingFunction!).EasingMode));
            Assert.All(Animations(morph), animation => Assert.Equal(morphDuration, animation.Duration));
        }

        Assert.Equal(Targets(toQuit), Targets(toReplay));
        Assert.All(new[] { open, close, toQuit, toReplay }.SelectMany(Animations), animation => Assert.Null(animation.From));
    });

    [Fact]
    public Task Escape_quits_and_space_plays_or_pauses_through_the_view_input_bindings() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(4);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        var view = new HistoryGlobalView { DataContext = host.Model };

        await HistoryGlobalReplayViewKit.LayOutAsync(view, Widths[1]);
        KeyBinding escape = view.InputBindings.OfType<KeyBinding>().Single(binding => binding.Key == Key.Escape);
        KeyBinding space = view.InputBindings.OfType<KeyBinding>().Single(binding => binding.Key == Key.Space);

        Assert.Same(host.Replay.QuitCommand, escape.Command);
        Assert.Same(host.Replay.PlayPauseCommand, space.Command);
        Assert.False(escape.Command.CanExecute(null), "Escape does nothing while no replay is open, so it still reaches the page.");
        Assert.False(space.Command.CanExecute(null));
    });

    [Fact]
    public Task The_arrow_and_page_keys_of_the_bar_step_a_commit_and_a_tenth_of_the_span() => wpf.RunAsync(async () =>
    {
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(12);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        await host.EnterAsync();
        host.Replay.Seek(0.5);
        int count = host.Replay.Count;

        Assert.True(HistoryGlobalReplayBarKeys.TryApply(Key.Right, host.Replay));
        Assert.Equal(count + 1, host.Replay.Count);
        Assert.True(HistoryGlobalReplayBarKeys.TryApply(Key.Left, host.Replay));
        Assert.Equal(count, host.Replay.Count);

        double position = host.Replay.Position;

        Assert.True(HistoryGlobalReplayBarKeys.TryApply(Key.PageUp, host.Replay));
        Assert.True(host.Replay.Position > position);
        Assert.True(HistoryGlobalReplayBarKeys.TryApply(Key.PageDown, host.Replay));
        Assert.False(HistoryGlobalReplayBarKeys.TryApply(Key.A, host.Replay));
    });

    private static async Task WaitForAsync(Func<bool> condition)
    {
        DateTime limit = DateTime.UtcNow + AnimationLimit;

        while (!condition())
        {
            if (DateTime.UtcNow > limit)
            {
                throw new TimeoutException("The animation did not reach its state in time.");
            }

            await Task.Delay(PollInterval);
        }
    }

    private static IEnumerable<DoubleAnimation> Animations(Storyboard storyboard)
    {
        return storyboard.Children.OfType<DoubleAnimation>();
    }

    private static string[] Targets(Storyboard storyboard)
    {
        return [.. Animations(storyboard).Select(animation => $"{Storyboard.GetTargetName(animation)}.{Storyboard.GetTargetProperty(animation).Path}").Distinct()];
    }
}
