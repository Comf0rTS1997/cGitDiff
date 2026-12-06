using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using cGitDiff.Changes;
using cGitDiff.Core.Stash;
using cGitDiff.Shell;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Themes;
using cGitDiff.Themes;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Stash;

/// <summary>The toss in the real shell window over a real repository, laid out and never shown: where the flight starts and ends, at two DPIs, and what a real stash and a closing window do to it.</summary>
[Collection(WpfCollection.Name)]
public sealed class StashTossShellTests : IDisposable
{
    private const double WindowWidth = 1280;
    private const double WindowHeight = 800;
    private const double Tolerance = 0.01;
    private const double LayoutDeadlineSeconds = 60;
    private const int PassDelayMilliseconds = 20;
    private const int Frames = 600;
    private const double FrameSeconds = 1.0 / 60;
    private const string FirstFile = "a.txt";
    private const string SecondFile = "b.txt";
    private const string StashLabel = "Stash changes";

    private readonly WpfAppFixture wpf;

    public StashTossShellTests(WpfAppFixture wpf)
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

    private static async Task UntilAsync(FrameworkElement root, Func<bool> done)
    {
        long start = Stopwatch.GetTimestamp();

        while (!done() && Stopwatch.GetElapsedTime(start).TotalSeconds < LayoutDeadlineSeconds)
        {
            await LayOutAsync(root);
            await Task.Delay(PassDelayMilliseconds);
        }

        Assert.True(done(), "The window did not reach the state the test needs.");
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        if (root is T found)
        {
            yield return found;
        }

        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            foreach (T inner in Descendants<T>(VisualTreeHelper.GetChild(root, index)))
            {
                yield return inner;
            }
        }
    }

    private static ListBoxItem RowOf(FrameworkElement root, string path)
    {
        return Descendants<ListBoxItem>(root).Single(item => item.DataContext is ChangesFileItem file && file.Path == path);
    }

    private static RotateTransform LidOf(ShellKit kit)
    {
        return (RotateTransform)Descendants<StashPickerButton>(kit.Root).Single().FindName("LidRotation");
    }

    // Steps the frames until every wait has ended and every flight has landed, and says whether the lid turned while a ball was in the air.
    private static bool PlayOut(ShellKit kit, RotateTransform lid)
    {
        bool lidOpened = false;

        for (int frame = 0; frame < Frames && (kit.Overlay.ActiveFlights > 0 || kit.Overlay.ActiveWaits > 0); frame++)
        {
            kit.ManualFrames.Step(FrameSeconds);
            lidOpened |= kit.Toss.AirborneCount > 0 && lid.HasAnimatedProperties;
        }

        return lidOpened;
    }

    private static Rect RectIn(FrameworkElement element, Visual space)
    {
        return element.TransformToVisual(space).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
    }

    private sealed class ShellKit : IDisposable
    {
        private readonly TempRepo repo = TempRepo.Init();
        private readonly AppTestComposition app;
        private readonly IServiceScope scope;
        private readonly double dpiScale;
        private bool isClosed;

        public ShellKit(double dpiScale)
            : this(dpiScale, true)
        {
        }

        public ShellKit(double dpiScale, bool windowsAnimations)
        {
            this.dpiScale = dpiScale;
            WindowsMotion = new MotionFakeSystemSetting(windowsAnimations);
            app = new AppTestComposition(services => services.AddSingleton<IMotionSystemSetting>(WindowsMotion));
            repo.CommitFile(FirstFile, "one\n", "first");
            repo.CommitFile(SecondFile, "two\n", "second");
            repo.Write(FirstFile, "one changed\n");
            repo.Write(SecondFile, "two changed\n");
            scope = app.Provider.CreateScope();
            Window = scope.ServiceProvider.GetRequiredService<ShellWindow>();
            Window.Closed += (_, _) => isClosed = true;
            Window.ApplyTemplate();
            Root = (FrameworkElement)VisualTreeHelper.GetChild(Window, 0);
            Overlay = (StashTossOverlay)Window.FindName("TossHost");
            Toss = scope.ServiceProvider.GetRequiredService<StashToss>();
            Overlay.Attach(Toss, ManualFrames);
        }

        public ShellWindow Window { get; }

        public MotionFakeSystemSetting WindowsMotion { get; }

        public IMotionService Motion => Services.GetRequiredService<IMotionService>();

        public TempRepo Repo => repo;

        public FrameworkElement Root { get; }

        public StashTossOverlay Overlay { get; }

        public StashToss Toss { get; }

        public StashTossManualFrames ManualFrames { get; } = new();

        public IServiceProvider Services => scope.ServiceProvider;

        public Task StashAsync(string path)
        {
            return Services.GetRequiredService<StashActions>().StashAsync(StashLabel, new StashPushRequest(null, false, false, false, [path]));
        }

        public async Task ShowChangesAsync()
        {
            await Services.GetRequiredService<IWorkspace>().SwitchToAsync(repo.Path, CancellationToken.None);
            await Services.GetRequiredService<IWorkspaceNavigator>().NavigateAsync(WorkspacePageKeys.Changes, null);
            await UntilAsync(Root, () => Descendants<ListBoxItem>(Root).Count(item => item.DataContext is ChangesFileItem) >= 2);

            // A tree takes a DPI at the moment it is set, so it comes after the page and its rows exist.
            StashTossDpi.Apply(Window, dpiScale);
            await UntilAsync(Root, () => Descendants<ListBoxItem>(Root).Count(item => item.DataContext is ChangesFileItem) >= 2);
        }

        public void Dispose()
        {
            if (!isClosed)
            {
                Window.Close();
            }

            scope.Dispose();
            app.Dispose();
            repo.Dispose();
        }
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    public Task The_flight_starts_at_the_selected_row_and_ends_at_the_icon_of_the_real_window(double dpiScale) => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(dpiScale);
        await kit.ShowChangesAsync();
        var button = Descendants<StashPickerButton>(kit.Root).Single();
        var row = RowOf(kit.Root, FirstFile);

        StashTossFlight flight = kit.Toss.Begin(new StashTossRequest(StashTossScope.Paths, [FirstFile]));
        flight.Succeed();
        kit.ManualFrames.Step(FrameSeconds);

        StashTossFlightView view = Assert.Single(kit.Overlay.Flights);
        StashTossTile tile = Assert.Single(view.Tiles);
        StashTossTrack track = view.Timeline.Track!;
        Rect rowRect = RectIn(row, kit.Overlay);
        Rect mouth = button.MouthIn(kit.Overlay);
        var picture = (BitmapSource)tile.Picture.Source;
        double scale = VisualTreeHelper.GetDpi(kit.Overlay).DpiScaleX;

        Assert.Equal(dpiScale, scale, Tolerance);
        Assert.Equal(rowRect.Left, tile.Bounds.Left, Tolerance);
        Assert.Equal(rowRect.Top, tile.Bounds.Top, Tolerance);
        Assert.Equal(rowRect.Width, tile.Bounds.Width, Tolerance);
        Assert.Equal(rowRect.Height, tile.Bounds.Height, Tolerance);
        Assert.Equal(rowRect.Left + (rowRect.Width / 2), track.Start.X, Tolerance);
        Assert.Equal(rowRect.Top + (rowRect.Height / 2), track.Start.Y, Tolerance);
        Assert.Equal(LayoutRounding.Round(kit.Overlay, rowRect.Width) * dpiScale, picture.PixelWidth, Tolerance);
        Assert.Equal(LayoutRounding.Round(kit.Overlay, rowRect.Height) * dpiScale, picture.PixelHeight, Tolerance);
        Assert.False(mouth.IsEmpty);
        Assert.True(RectIn(button, kit.Overlay).Contains(mouth), "The mouth lies inside the icon button.");
        Assert.Equal(mouth.Left + (mouth.Width / 2), track.End.X, Tolerance);
        Assert.Equal(mouth.Top, track.End.Y - (track.BallDiameter * track.LandScale / 2), Tolerance);
        Assert.Equal(mouth.Top, view.Root.Clip.Bounds.Bottom, Tolerance);
        Assert.True(track.Start.X < track.End.X && track.Start.Y < track.End.Y, "The rows are up and to the left of the icon.");
    });

    [Fact]
    public Task Only_the_rows_a_stash_of_files_takes_are_crumpled() => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(1);
        await kit.ShowChangesAsync();

        StashTossFlight first = kit.Toss.Begin(new StashTossRequest(StashTossScope.Paths, [SecondFile]));

        Assert.Equal(RectIn(RowOf(kit.Root, SecondFile), kit.Overlay).Top, Assert.Single(Assert.Single(kit.Overlay.Waits).Tiles).Bounds.Top, Tolerance);

        first.Succeed();
        kit.ManualFrames.Step(FrameSeconds);
        kit.Toss.Begin(new StashTossRequest(StashTossScope.All, []));

        Assert.Single(Assert.Single(kit.Overlay.Flights).Tiles);
        Assert.Equal(2, Assert.Single(kit.Overlay.Waits).Tiles.Count);
    });

    [Fact]
    public Task A_real_stash_tosses_its_rows_into_the_icon_and_the_lid_of_the_real_button_follows() => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(1);
        await kit.ShowChangesAsync();
        var button = Descendants<StashPickerButton>(kit.Root).Single();
        var lid = (RotateTransform)button.FindName("LidRotation");
        var shake = (RotateTransform)button.FindName("ShakeRotation");
        StashTossFlight? flight = null;
        kit.Toss.Started += (_, started) => flight = started;

        Task stashing = kit.Services.GetRequiredService<ChangesOperations>().StashAllAsync();

        Assert.Equal(1, kit.Overlay.ActiveWaits);
        Assert.Equal(2, kit.Overlay.Waits[0].Tiles.Count);
        Assert.Equal(0, kit.Overlay.ActiveFlights);

        await stashing;

        Assert.Equal(StashTossOutcome.Succeeded, flight!.Outcome);

        for (int frame = 0; frame < Frames && (kit.Overlay.ActiveFlights > 0 || kit.Overlay.ActiveWaits > 0); frame++)
        {
            kit.ManualFrames.Step(1.0 / 60);

            if (kit.Toss.AirborneCount > 0)
            {
                Assert.True(lid.HasAnimatedProperties, "The lid is opening for the ball.");
            }
        }

        Assert.Equal(0, kit.Overlay.ActiveFlights);
        Assert.True(flight.IsDone);
        Assert.True(shake.HasAnimatedProperties, "The icon shakes after the landing.");
        Assert.Empty(kit.Overlay.Children);
    });

    [Fact]
    public Task A_stash_through_StashActions_flies_and_opens_the_lid_by_default_although_windows_has_animations_off() => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(1, false);
        await kit.ShowChangesAsync();
        RotateTransform lid = LidOf(kit);

        Task stashing = kit.StashAsync(FirstFile);

        Assert.False(kit.WindowsMotion.AnimationsEnabled);
        Assert.Equal(MotionPreference.On, kit.Motion.Preference);
        Assert.Equal(1, kit.Overlay.ActiveWaits);

        await stashing;

        Assert.True(PlayOut(kit, lid), "The lid opened for the ball.");
        Assert.Equal(0, kit.Overlay.ActiveFlights);
    });

    [Fact]
    public Task With_animations_off_a_stash_plays_no_flight_and_no_lid() => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(1, true);
        await kit.ShowChangesAsync();
        RotateTransform lid = LidOf(kit);
        kit.Motion.SetPreference(MotionPreference.Off);

        Task stashing = kit.StashAsync(FirstFile);

        Assert.Equal(0, kit.Overlay.ActiveFlights);

        await stashing;

        Assert.False(PlayOut(kit, lid), "The lid opened for a ball.");
        Assert.Equal(0, kit.Overlay.ActiveFlights);
        Assert.Equal(0, kit.Overlay.ActiveWaits);
        Assert.False(lid.HasAnimatedProperties);
        Assert.Equal(0, kit.Toss.AirborneCount);
        Assert.Empty(kit.Overlay.Children);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Use_system_setting_flies_only_when_windows_has_animations_on(bool windowsAnimations) => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(1, windowsAnimations);
        await kit.ShowChangesAsync();
        kit.Motion.SetPreference(MotionPreference.System);

        Task stashing = kit.StashAsync(FirstFile);

        Assert.Equal(1, kit.Overlay.ActiveWaits);

        await stashing;

        Assert.Equal(windowsAnimations, PlayOut(kit, LidOf(kit)));
    });

    [Fact]
    public Task Under_use_system_setting_a_change_of_windows_applies_to_the_open_window_and_the_next_stash() => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(1, false);
        await kit.ShowChangesAsync();
        RotateTransform lid = LidOf(kit);
        kit.Motion.SetPreference(MotionPreference.System);

        Assert.False(MotionScope.GetAnimationsOn(kit.Window));

        kit.WindowsMotion.Raise(true);

        Assert.True(MotionScope.GetAnimationsOn(kit.Window));
        Assert.True(MotionScope.GetAnimationsOn(kit.Overlay));

        Task first = kit.StashAsync(FirstFile);
        Assert.Equal(1, kit.Overlay.ActiveWaits);
        await first;
        Assert.True(PlayOut(kit, lid), "The lid opened for the ball.");

        kit.WindowsMotion.Raise(false);

        Assert.False(MotionScope.GetAnimationsOn(kit.Window));

        Task second = kit.StashAsync(SecondFile);
        await second;
        Assert.False(PlayOut(kit, lid), "The lid opened for a ball.");
    });

    [Fact]
    public Task Switching_the_setting_with_the_window_open_applies_to_the_next_stash() => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(1, false);
        await kit.ShowChangesAsync();
        RotateTransform lid = LidOf(kit);

        Task first = kit.StashAsync(FirstFile);
        Assert.Equal(1, kit.Overlay.ActiveWaits);
        await first;
        PlayOut(kit, lid);

        kit.Motion.SetPreference(MotionPreference.Off);

        Assert.False(MotionScope.GetAnimationsOn(kit.Window));
        Assert.False(MotionScope.GetAnimationsOn(kit.Overlay));

        Task second = kit.StashAsync(SecondFile);
        await second;
        Assert.False(PlayOut(kit, lid), "The lid opened for a ball.");

        kit.Motion.SetPreference(MotionPreference.On);
        kit.Repo.Write(FirstFile, "one changed again\n");

        Task third = kit.StashAsync(FirstFile);
        Assert.Equal(1, kit.Overlay.ActiveWaits);
        await third;
        Assert.True(PlayOut(kit, lid), "The lid opened for the ball.");
    });

    [Fact]
    public Task Switching_animations_off_with_a_ball_in_the_air_lets_the_flight_land_and_leaves_nothing_behind() => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(1, false);
        await kit.ShowChangesAsync();
        RotateTransform lid = LidOf(kit);
        var shake = (RotateTransform)Descendants<StashPickerButton>(kit.Root).Single().FindName("ShakeRotation");
        await kit.StashAsync(FirstFile);

        for (int frame = 0; frame < Frames && kit.Toss.AirborneCount == 0; frame++)
        {
            kit.ManualFrames.Step(FrameSeconds);
        }

        Assert.Equal(1, kit.Toss.AirborneCount);

        kit.Motion.SetPreference(MotionPreference.Off);
        PlayOut(kit, lid);

        Assert.Equal(0, kit.Overlay.ActiveFlights);
        Assert.Empty(kit.Overlay.Children);
        Assert.Equal(0, kit.Toss.AirborneCount);
        Assert.False(kit.ManualFrames.IsRunning);
        Assert.True(shake.HasAnimatedProperties, "The icon still shakes after the landing.");
    });

    [Fact]
    public Task With_no_changes_page_shown_only_the_icon_plays() => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(1);
        await kit.ShowChangesAsync();
        await kit.Services.GetRequiredService<IWorkspaceNavigator>().NavigateAsync(WorkspacePageKeys.History, null);
        await LayOutAsync(kit.Root);

        StashTossFlight flight = kit.Toss.Begin(new StashTossRequest(StashTossScope.All, []));
        flight.Succeed();
        kit.ManualFrames.Step(FrameSeconds);

        StashTossFlightView view = Assert.Single(kit.Overlay.Flights);
        Assert.Null(view.Ball);
        Assert.Empty(view.Tiles);
    });

    [Fact]
    public Task Closing_the_real_window_mid_flight_leaves_no_ball_no_frames_and_no_lid_animation() => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(1);
        await kit.ShowChangesAsync();
        var button = Descendants<StashPickerButton>(kit.Root).Single();
        var lid = (RotateTransform)button.FindName("LidRotation");
        StashTossFlight flight = kit.Toss.Begin(new StashTossRequest(StashTossScope.All, []));
        flight.Succeed();

        for (int frame = 0; frame < Frames && kit.Toss.AirborneCount == 0; frame++)
        {
            kit.ManualFrames.Step(1.0 / 60);
        }

        Assert.True(lid.HasAnimatedProperties);
        Assert.Equal(1, kit.Toss.AirborneCount);

        kit.Window.Close();
        button.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));

        Assert.Equal(0, kit.Overlay.ActiveFlights);
        Assert.False(kit.Overlay.IsAttached);
        Assert.False(kit.ManualFrames.IsRunning);
        Assert.Equal(0, kit.Toss.AirborneCount);
        Assert.True(flight.IsDone);
        Assert.False(lid.HasAnimatedProperties);
    });

    [Fact]
    public Task Closing_the_real_window_while_git_works_leaves_no_cover_no_frames_and_no_spin_behind() => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(1);
        await kit.ShowChangesAsync();
        var button = Descendants<StashPickerButton>(kit.Root).Single();
        var lid = (RotateTransform)button.FindName("LidRotation");
        StashTossFlight flight = kit.Toss.Begin(new StashTossRequest(StashTossScope.All, []));
        StashTossWaitView wait = Assert.Single(kit.Overlay.Waits);

        for (int frame = 0; frame < Frames && wait.Cover is null; frame++)
        {
            kit.ManualFrames.Step(FrameSeconds);
        }

        StashTossCover cover = Assert.IsType<StashTossCover>(wait.Cover);
        Assert.Contains(cover, kit.Overlay.Children.OfType<StashTossCover>());

        kit.Window.Close();
        button.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));

        Assert.Equal(0, kit.Overlay.ActiveWaits);
        Assert.Equal(0, kit.Overlay.ActiveFlights);
        Assert.False(kit.Overlay.IsAttached);
        Assert.Empty(kit.Overlay.Children);
        Assert.False(kit.ManualFrames.IsRunning);
        Assert.Null(VisualTreeHelper.GetParent(cover));
        Assert.Equal(0, kit.Toss.AirborneCount);
        Assert.True(flight.IsDone);
        Assert.False(lid.HasAnimatedProperties);
    });

    [Fact]
    public Task The_overlay_is_the_top_layer_of_the_window_and_takes_no_input() => wpf.RunAsync(async () =>
    {
        using var kit = new ShellKit(1);
        await LayOutAsync(kit.Root);

        var parent = (Grid)VisualTreeHelper.GetParent(kit.Overlay);

        Assert.Same(kit.Overlay, parent.Children[^1]);
        Assert.False(kit.Overlay.IsHitTestVisible);
        Assert.False(kit.Overlay.Focusable);
        Assert.Equal(parent.RowDefinitions.Count, Grid.GetRowSpan(kit.Overlay));
    });
}
