using System.Windows;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Windowing;

namespace cGitDiff.Tests.App;

[Collection(WpfCollection.Name)]
public sealed class WindowPlacementTests : IDisposable
{
    private static readonly Rect OneScreen = new(0, 0, 1920, 1080);
    private static readonly Rect TwoScreens = new(-1920, 0, 3840, 1080);
    private static readonly Rect PrimaryWorkArea = new(0, 0, 1920, 1040);
    private static readonly Size Minimum = new(800, 600);

    private readonly string folder = TempDirectory.Create("placement");
    private readonly SettingsHolder settings;
    private readonly WpfAppFixture wpf;

    public WindowPlacementTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
        settings = new SettingsHolder(folder);
    }

    public void Dispose()
    {
        settings.Dispose();
        TempDirectory.Delete(folder);
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public void A_place_that_is_still_on_screen_is_kept_as_saved()
    {
        var saved = new ShellWindowPlacement(100, 80, 1200, 800, false);

        Assert.Equal(saved, WindowingPlacementFitter.Fit(saved, OneScreen, PrimaryWorkArea, Minimum));
    }

    [Fact]
    public void A_place_on_a_monitor_that_is_gone_is_centred_on_the_primary_one()
    {
        var saved = new ShellWindowPlacement(-1500, 100, 1200, 800, true);

        ShellWindowPlacement fitted = WindowingPlacementFitter.Fit(saved, OneScreen, PrimaryWorkArea, Minimum);

        Assert.Equal(360, fitted.Left);
        Assert.Equal(120, fitted.Top);
        Assert.True(fitted.IsMaximized);
    }

    [Fact]
    public void A_place_on_a_second_monitor_that_still_exists_is_kept_even_with_negative_coordinates()
    {
        var saved = new ShellWindowPlacement(-1700, 50, 1000, 700, false);

        Assert.Equal(saved, WindowingPlacementFitter.Fit(saved, TwoScreens, PrimaryWorkArea, Minimum));
    }

    [Fact]
    public void A_window_larger_than_the_screens_is_cut_down_and_one_below_the_minimum_is_raised()
    {
        ShellWindowPlacement huge = WindowingPlacementFitter.Fit(new ShellWindowPlacement(0, 0, 9000, 9000, false), OneScreen, PrimaryWorkArea, Minimum);
        ShellWindowPlacement tiny = WindowingPlacementFitter.Fit(new ShellWindowPlacement(10, 10, 100, 100, false), OneScreen, PrimaryWorkArea, Minimum);

        Assert.Equal((1920d, 1080d), (huge.Width, huge.Height));
        Assert.Equal((800d, 600d), (tiny.Width, tiny.Height));
    }

    [Fact]
    public void A_title_bar_pushed_off_the_bottom_cannot_be_reached_so_the_window_is_moved_back()
    {
        ShellWindowPlacement fitted = WindowingPlacementFitter.Fit(new ShellWindowPlacement(100, 1075, 900, 700, false), OneScreen, PrimaryWorkArea, Minimum);

        Assert.True(fitted.Top < 1000);
    }

    [Fact]
    public Task A_saved_window_is_restored_before_it_is_shown() => wpf.RunAsync(() =>
    {
        settings.Store.Update<WindowingPlacementSettings>(current => current.WithWindow(typeof(Window).FullName!, new ShellWindowPlacement(150, 120, 900, 650, false)));
        var keeper = new WindowingPlacementKeeper(settings.Store);
        var window = new Window { ResizeMode = ResizeMode.CanResize };

        keeper.Attach(window, 0);

        Assert.Equal((150d, 120d, 900d, 650d), (window.Left, window.Top, window.Width, window.Height));
        Assert.Equal(WindowStartupLocation.Manual, window.WindowStartupLocation);

    });

    [Fact]
    public void Closing_stores_the_restore_bounds_and_the_maximized_state_under_the_window_kind()
    {
        var keeper = new WindowingPlacementKeeper(settings.Store);

        keeper.Remember(typeof(Window), new Rect(300, 200, 1000, 700), WindowState.Maximized);
        keeper.Remember(typeof(Window), Rect.Empty, WindowState.Normal);

        ShellWindowPlacement remembered = settings.Store.Get<WindowingPlacementSettings>().Windows[typeof(Window).FullName!];
        Assert.Equal(new ShellWindowPlacement(300, 200, 1000, 700, true), remembered);
    }

    [Fact]
    public Task A_second_window_of_the_same_kind_is_shifted_by_the_cascade_step() => wpf.RunAsync(() =>
    {
        settings.Store.Update<WindowingPlacementSettings>(current => current.WithWindow(typeof(Window).FullName!, new ShellWindowPlacement(150, 120, 900, 650, false)));
        var keeper = new WindowingPlacementKeeper(settings.Store);
        var second = new Window { ResizeMode = ResizeMode.CanResize };

        keeper.Attach(second, 1);

        Assert.Equal((182d, 152d), (second.Left, second.Top));
    });
}
