using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.History;
using cGitDiff.Themes;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Themes;

/// <summary>The history views and the tab underline in the real, laid-out, never-shown shell window: they play by default although Windows has animations off, and stop when the setting is Off.</summary>
[Collection(WpfCollection.Name)]
public sealed class MotionWindowTests : IDisposable
{
    private const double WindowWidth = 1280;
    private const double WindowHeight = 800;
    private const int LegendTriggerCount = 4;
    private const int ReplayMinutes = 4;
    private const int NoTimestamp = 0;
    private const int FirstRevealed = 1;
    private const int LaterRevealed = 4;
    private const int PoppingNodes = LaterRevealed - FirstRevealed;
    private const string TossHostName = "TossHost";
    private const string CommandBarName = "CommandBar";
    private const string TabIndicatorName = "TabIndicator";
    private const string TabIndicatorShiftName = "TabIndicatorShift";
    private const string RepoFile = "a.txt";
    private const string RepoContent = "one\n";

    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);

    private readonly WpfAppFixture wpf;

    public MotionWindowTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static async Task LayOutAsync(FrameworkElement root)
    {
        root.Measure(new Size(WindowWidth, WindowHeight));
        root.Arrange(new Rect(0, 0, WindowWidth, WindowHeight));
        root.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }

    private static void Reveal(HistoryGlobalViewModel model, HistoryGlobalReplayPlan plan, int count)
    {
        model.ApplyReveal(new HistoryGlobalReveal(plan, count));
    }

    // The pointer enters the legend, which is what starts its grow animation.
    private static void Hover(HistoryGlobalView view)
    {
        view.Legend.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, NoTimestamp) { RoutedEvent = Mouse.MouseEnterEvent });
    }

    private static bool IsSliding(ShellCommandBar bar)
    {
        return ((FrameworkElement)bar.FindName(TabIndicatorName)).HasAnimatedProperties || ((Transform)bar.FindName(TabIndicatorShiftName)).HasAnimatedProperties;
    }

    private sealed class WindowKit : IDisposable
    {
        private readonly AppTestComposition app;
        private readonly IServiceScope scope;
        private bool isClosed;

        public WindowKit(bool windowsAnimations)
        {
            WindowsMotion = new MotionFakeSystemSetting(windowsAnimations);
            app = new AppTestComposition(services => services.AddSingleton<IMotionSystemSetting>(WindowsMotion));
            scope = app.Provider.CreateScope();
            Window = scope.ServiceProvider.GetRequiredService<ShellWindow>();
            Window.Closed += (_, _) => isClosed = true;
            Window.ApplyTemplate();
            Root = (FrameworkElement)VisualTreeHelper.GetChild(Window, 0);
        }

        public ShellWindow Window { get; }

        public FrameworkElement Root { get; }

        public MotionFakeSystemSetting WindowsMotion { get; }

        public IMotionService Motion => app.Provider.GetRequiredService<IMotionService>();

        public IServiceProvider Services => scope.ServiceProvider;

        // The element joins the window tree the way a page does, so it takes its motion from the window and nothing is set on it.
        public async Task<T> HostAsync<T>(T element)
            where T : FrameworkElement
        {
            var layer = (Grid)VisualTreeHelper.GetParent((DependencyObject)Window.FindName(TossHostName));
            Grid.SetRowSpan(element, layer.RowDefinitions.Count);
            layer.Children.Insert(0, element);
            await LayOutAsync(Root);
            return element;
        }

        public void Dispose()
        {
            if (!isClosed)
            {
                Window.Close();
            }

            scope.Dispose();
            app.Dispose();
        }
    }

    [Fact]
    public Task The_replay_opens_with_a_slide_by_default_although_windows_has_animations_off() => wpf.RunAsync(async () =>
    {
        using var kit = new WindowKit(false);
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(ReplayMinutes);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        var view = await kit.HostAsync(new HistoryGlobalView { DataContext = host.Model });

        host.Replay.ToggleCommand.Execute(null);
        await host.Replay.EnterTask;

        Assert.False(kit.WindowsMotion.AnimationsEnabled);
        Assert.True(MotionScope.GetAnimationsOn(view));
        Assert.True(view.ReplayStrip.HasAnimatedProperties, "The control is sliding open.");
        Assert.True(view.ReplayStrip.Reveal < 1, "The control has not jumped to its end state.");
    });

    [Fact]
    public Task With_animations_off_the_replay_opens_and_closes_at_once_and_the_legend_does_not_animate() => wpf.RunAsync(async () =>
    {
        using var kit = new WindowKit(true);
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(ReplayMinutes);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        kit.Motion.SetPreference(MotionPreference.Off);
        var view = await kit.HostAsync(new HistoryGlobalView { DataContext = host.Model });

        host.Replay.ToggleCommand.Execute(null);
        await host.Replay.EnterTask;

        Assert.False(MotionScope.GetAnimationsOn(view));
        Assert.Empty(view.Legend.Triggers);
        Assert.False(view.ReplayStrip.HasAnimatedProperties);
        Assert.Equal(1, view.ReplayStrip.Reveal);
        Assert.Equal(1, view.QuitGlyph.Opacity);

        host.Replay.Quit();

        Assert.False(view.ReplayStrip.HasAnimatedProperties);
        Assert.Equal(0, view.ReplayStrip.Reveal);
        Assert.Equal(1, view.ReplayGlyph.Opacity);
    });

    [Fact]
    public Task Switching_the_setting_with_the_window_open_changes_the_view_and_its_legend_at_once() => wpf.RunAsync(async () =>
    {
        using var kit = new WindowKit(false);
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(ReplayMinutes);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        var view = await kit.HostAsync(new HistoryGlobalView { DataContext = host.Model });

        Assert.Equal(LegendTriggerCount, view.Legend.Triggers.Count);

        kit.Motion.SetPreference(MotionPreference.Off);

        Assert.False(MotionScope.GetAnimationsOn(view));
        Assert.Empty(view.Legend.Triggers);

        Hover(view);

        Assert.False(view.LegendFull.HasAnimatedProperties, "The legend does not grow while animations are off.");

        host.Replay.ToggleCommand.Execute(null);
        await host.Replay.EnterTask;

        Assert.False(view.ReplayStrip.HasAnimatedProperties);
        Assert.Equal(1, view.ReplayStrip.Reveal);

        host.Replay.Quit();
        kit.Motion.SetPreference(MotionPreference.On);

        Assert.True(MotionScope.GetAnimationsOn(view));
        Assert.Equal(LegendTriggerCount, view.Legend.Triggers.Count);

        Hover(view);

        Assert.True(view.LegendFull.HasAnimatedProperties, "The restored triggers grow the legend again.");

        host.Replay.ToggleCommand.Execute(null);
        await host.Replay.EnterTask;

        Assert.True(view.ReplayStrip.HasAnimatedProperties, "The control slides open again.");
    });

    [Fact]
    public Task Switching_animations_off_with_the_replay_sliding_open_ends_the_slide_and_the_next_open_and_close_snap() => wpf.RunAsync(async () =>
    {
        using var kit = new WindowKit(false);
        using TempRepo repo = HistoryGlobalReplayRepos.Minutes(ReplayMinutes);
        using var host = new HistoryGlobalReplayTestHost(repo, new HistoryGlobalReplayFakeTime());
        await host.LoadAsync();
        var view = await kit.HostAsync(new HistoryGlobalView { DataContext = host.Model });

        host.Replay.ToggleCommand.Execute(null);
        await host.Replay.EnterTask;

        Assert.True(view.ReplayStrip.HasAnimatedProperties, "The control is sliding open.");
        Assert.True(view.ReplayStrip.Reveal < 1);

        kit.Motion.SetPreference(MotionPreference.Off);

        Assert.Equal(1, view.ReplayStrip.Reveal);
        Assert.Equal(1, view.QuitGlyph.Opacity);
        Assert.True(host.Replay.IsOpen);

        await Dispatcher.Yield(DispatcherPriority.ContextIdle);

        Assert.False(view.ReplayStrip.HasAnimatedProperties);

        host.Replay.Quit();

        Assert.False(view.ReplayStrip.HasAnimatedProperties);
        Assert.Equal(0, view.ReplayStrip.Reveal);

        host.Replay.ToggleCommand.Execute(null);
        await host.Replay.EnterTask;

        Assert.True(host.Replay.IsOpen);
        Assert.False(view.ReplayStrip.HasAnimatedProperties);
        Assert.Equal(1, view.ReplayStrip.Reveal);
        Assert.Equal(1, view.ReplayControl.Opacity);
    });

    [Fact]
    public Task The_canvas_pops_new_nodes_by_default_although_windows_has_animations_off() => wpf.RunAsync(async () =>
    {
        using var kit = new WindowKit(false);
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        var canvas = await kit.HostAsync(new HistoryGlobalCanvas { Model = host.Model });
        host.Model.FitAllCommand.Execute(null);
        HistoryGlobalReplayPlan plan = HistoryGlobalReplayPlan.Build(host.Model.Layout!, CancellationToken.None);

        Reveal(host.Model, plan, FirstRevealed);
        canvas.RenderAt(TimeSpan.Zero);
        Reveal(host.Model, plan, LaterRevealed);
        canvas.RenderAt(Frame);

        Assert.False(kit.WindowsMotion.AnimationsEnabled);
        Assert.Equal(PoppingNodes, canvas.PopCount);
    });

    [Fact]
    public Task With_animations_off_the_canvas_shows_new_nodes_without_a_pop_and_pops_again_when_switched_on() => wpf.RunAsync(async () =>
    {
        using var kit = new WindowKit(true);
        using TempRepo repo = HistoryGlobalViewModelTestsRepo.Build();
        using var host = new HistoryGlobalTestHost(repo);
        await host.LoadAsync();
        var canvas = await kit.HostAsync(new HistoryGlobalCanvas { Model = host.Model });
        host.Model.FitAllCommand.Execute(null);
        HistoryGlobalReplayPlan plan = HistoryGlobalReplayPlan.Build(host.Model.Layout!, CancellationToken.None);
        kit.Motion.SetPreference(MotionPreference.Off);

        Reveal(host.Model, plan, FirstRevealed);
        canvas.RenderAt(TimeSpan.Zero);
        Reveal(host.Model, plan, LaterRevealed);
        canvas.RenderAt(Frame);

        Assert.Equal(0, canvas.PopCount);

        kit.Motion.SetPreference(MotionPreference.On);
        Reveal(host.Model, plan, FirstRevealed);
        canvas.RenderAt(Frame * 2);
        Reveal(host.Model, plan, LaterRevealed);
        canvas.RenderAt(Frame * 3);

        Assert.Equal(PoppingNodes, canvas.PopCount);
    });

    [Fact]
    public Task A_change_of_windows_that_arrives_on_another_thread_is_applied_on_the_thread_of_the_window() => wpf.RunAsync(async () =>
    {
        using var kit = new WindowKit(false);
        kit.Motion.SetPreference(MotionPreference.System);

        Assert.False(MotionScope.GetAnimationsOn(kit.Window));

        await Task.Run(() => kit.WindowsMotion.Raise(true));
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);

        Assert.True(MotionScope.GetAnimationsOn(kit.Window));
    });

    [Fact]
    public Task A_closed_window_no_longer_follows_the_setting() => wpf.RunAsync(() =>
    {
        using var kit = new WindowKit(false);
        kit.Window.Close();

        kit.Motion.SetPreference(MotionPreference.Off);

        Assert.True(MotionScope.GetAnimationsOn(kit.Window));
    });

    [Theory]
    [InlineData(MotionPreference.On, true)]
    [InlineData(MotionPreference.Off, false)]
    public Task With_On_or_Off_a_change_of_windows_leaves_the_window_value_alone(MotionPreference preference, bool expected) => wpf.RunAsync(() =>
    {
        using var kit = new WindowKit(true);
        kit.Motion.SetPreference(preference);
        var heard = 0;
        kit.Motion.Changed += (_, _) => heard++;

        kit.WindowsMotion.Raise(false);
        kit.WindowsMotion.Raise(true);

        Assert.Equal(0, heard);
        Assert.Equal(expected, MotionScope.GetAnimationsOn(kit.Window));
    });

    [Theory]
    [InlineData(MotionPreference.On, true)]
    [InlineData(MotionPreference.Off, false)]
    public Task The_underline_slides_to_the_new_tab_only_while_animations_are_on(MotionPreference preference, bool slides) => wpf.RunAsync(async () =>
    {
        using var repo = TempRepo.Init();
        repo.CommitFile(RepoFile, RepoContent, "first");
        using var kit = new WindowKit(false);
        await kit.Services.GetRequiredService<IWorkspace>().SwitchToAsync(repo.Path, CancellationToken.None);
        var navigator = kit.Services.GetRequiredService<IWorkspaceNavigator>();
        await navigator.NavigateAsync(WorkspacePageKeys.Changes, null);
        await LayOutAsync(kit.Root);
        var bar = (ShellCommandBar)kit.Window.FindName(CommandBarName);
        kit.Motion.SetPreference(preference);
        var slidingAtTheSwitch = false;
        var sampled = false;
        var commandBar = ((ShellViewModel)kit.Window.DataContext).CommandBar;

        // The bar's own handler ran first, so this reads the state right after the underline was told about the switch.
        commandBar.PropertyChanged += (_, e) =>
        {
            if (!sampled && e.PropertyName == nameof(ShellCommandBarViewModel.IsHistoryActive) && commandBar.IsHistoryActive)
            {
                sampled = true;
                slidingAtTheSwitch = IsSliding(bar);
            }
        };

        await navigator.NavigateAsync(WorkspacePageKeys.History, null);

        Assert.True(sampled);
        Assert.Equal(slides, slidingAtTheSwitch);
    });
}
