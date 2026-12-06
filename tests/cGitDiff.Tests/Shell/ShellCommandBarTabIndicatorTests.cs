using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Themes;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Shell;

/// <summary>The accent underline below the Changes and History tabs slides to the tab that becomes active, unless motion is off.</summary>
[Collection(WpfCollection.Name)]
public sealed class ShellCommandBarTabIndicatorTests : IDisposable
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;
    private const double OnePixel = 1;

    private readonly WpfAppFixture wpf;

    public ShellCommandBarTabIndicatorTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static async Task LayOutAsync(FrameworkElement element)
    {
        element.Measure(new Size(LayoutWidth, LayoutHeight));
        element.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }

    private static Border Indicator(ShellCommandBar bar) => Assert.IsType<Border>(bar.FindName("TabIndicator"));

    private static TranslateTransform Shift(ShellCommandBar bar) => Assert.IsType<TranslateTransform>(bar.FindName("TabIndicatorShift"));

    // Where the underline belongs: the tab's left edge in the layer, inset by the demo's 12 px on each side.
    private static (double Left, double Width) Under(ShellCommandBar bar, string tabName)
    {
        var tab = Assert.IsAssignableFrom<FrameworkElement>(bar.FindName(tabName));
        var layer = Assert.IsAssignableFrom<FrameworkElement>(bar.FindName("TabIndicatorLayer"));
        var inset = (Thickness)Application.Current.FindResource("ViewTabIndicatorMargin");
        return (tab.TransformToVisual(layer).Transform(new Point(0, 0)).X + inset.Left, tab.ActualWidth - inset.Left - inset.Right);
    }

    private static void AssertUnder(ShellCommandBar bar, string tabName)
    {
        var expected = Under(bar, tabName);
        Assert.True(Indicator(bar).Visibility == Visibility.Visible, "The underline shows.");
        Assert.InRange(RestingX(bar), expected.Left - OnePixel, expected.Left + OnePixel);
        Assert.InRange(RestingWidth(bar), expected.Width - OnePixel, expected.Width + OnePixel);
    }

    // Where the underline ends up: an animation does not tick without a shown window, so the resting value is what a finished slide leaves.
    private static double RestingX(ShellCommandBar bar) => (double)Shift(bar).GetAnimationBaseValue(TranslateTransform.XProperty);

    private static double RestingWidth(ShellCommandBar bar) => (double)Indicator(bar).GetAnimationBaseValue(FrameworkElement.WidthProperty);

    private static bool Sliding(ShellCommandBar bar) => Shift(bar).HasAnimatedProperties || Indicator(bar).HasAnimatedProperties;

    // The bar's own handler runs first, so this reads the state right after the underline was told about the switch, before any time passes.
    private static void SampleAtTheSwitch(ShellTestHost host, ShellCommandBar bar, Action<bool> sample)
    {
        var sampled = false;
        host.CommandBar.PropertyChanged += (_, e) =>
        {
            if (!sampled && e.PropertyName == nameof(ShellCommandBarViewModel.IsHistoryActive) && host.CommandBar.IsHistoryActive)
            {
                sampled = true;
                sample(Sliding(bar));
            }
        };
    }

    private static async Task<(ShellTestHost Host, ShellCommandBar Bar)> BarOnAsync(WorkspacePageKey page, bool motion)
    {
        var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        await host.Navigator.NavigateAsync(page, null);
        var bar = new ShellCommandBar { DataContext = host.CommandBar };
        MotionScope.SetAnimationsOn(bar, motion);
        await LayOutAsync(bar);
        return (host, bar);
    }

    [Fact]
    public Task OnFirstShow_TheUnderlineAppearsUnderTheActiveTab_WithNoSlideFromTheEdge() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        var (host, bar) = await BarOnAsync(WorkspacePageKeys.Changes, true);
        using var owner = host;

        AssertUnder(bar, "ChangesTab");
        Assert.True(RestingX(bar) > 0, "It did not start at x = 0.");
        Assert.False(Sliding(bar));
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task WithNoRepository_NoTabIsActive_SoTheUnderlineIsHidden_AndAppearsInPlaceWhenOneOpens() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        var bar = new ShellCommandBar { DataContext = host.CommandBar };
        await LayOutAsync(bar);
        Assert.Equal(Visibility.Collapsed, Indicator(bar).Visibility);

        host.Workspace.Focus(ShellSnapshots.Repo);
        await host.Navigator.NavigateAsync(WorkspacePageKeys.History, null);
        await LayOutAsync(bar);

        AssertUnder(bar, "HistoryTab");
        Assert.False(Sliding(bar));
    });

    [Fact]
    public Task EachSwitch_LeavesTheUnderlineUnderTheNewTab() => wpf.RunAsync(async () =>
    {
        var (host, bar) = await BarOnAsync(WorkspacePageKeys.Changes, false);
        using var owner = host;

        await host.Navigator.NavigateAsync(WorkspacePageKeys.History, null);
        await LayOutAsync(bar);
        AssertUnder(bar, "HistoryTab");

        await host.Navigator.NavigateAsync(WorkspacePageKeys.Changes, null);
        await LayOutAsync(bar);
        AssertUnder(bar, "ChangesTab");
    });

    [Fact]
    public Task WithMotionAllowed_ASwitchSlidesTheUnderline_AndItLandsUnderTheNewTab() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        var (host, bar) = await BarOnAsync(WorkspacePageKeys.Changes, true);
        using var owner = host;
        var slidingAtTheSwitch = false;
        SampleAtTheSwitch(host, bar, sliding => slidingAtTheSwitch = sliding);

        await host.Navigator.NavigateAsync(WorkspacePageKeys.History, null);

        Assert.True(slidingAtTheSwitch, "An animation runs.");
        await LayOutAsync(bar);
        AssertUnder(bar, "HistoryTab");
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task WithMotionReduced_ASwitchMovesTheUnderlineAtOnce_WithNoAnimation() => wpf.RunAsync(async () =>
    {
        var (host, bar) = await BarOnAsync(WorkspacePageKeys.Changes, false);
        using var owner = host;

        await host.Navigator.NavigateAsync(WorkspacePageKeys.History, null);

        Assert.False(Sliding(bar), "No animation runs.");
        Assert.True(RestingX(bar) > Under(bar, "ChangesTab").Left, "It already moved.");
        await LayOutAsync(bar);
        Assert.False(Sliding(bar));
        AssertUnder(bar, "HistoryTab");
    });

    [Fact]
    public Task TurningMotionOffMidSlide_StopsItAtTheNewPlace() => wpf.RunAsync(async () =>
    {
        var (host, bar) = await BarOnAsync(WorkspacePageKeys.Changes, true);
        using var owner = host;
        var slidingAtTheSwitch = false;
        SampleAtTheSwitch(host, bar, sliding =>
        {
            slidingAtTheSwitch = sliding;
            MotionScope.SetAnimationsOn(bar, false);
        });

        await host.Navigator.NavigateAsync(WorkspacePageKeys.History, null);
        await LayOutAsync(bar);

        Assert.True(slidingAtTheSwitch);
        Assert.False(Sliding(bar));
        AssertUnder(bar, "HistoryTab");
    });

    [Fact]
    public Task ACountThatAppearsOnTheChangesTab_MovesTheHistoryTab_AndTheUnderlineFollowsAtOnce() => wpf.RunAsync(async () =>
    {
        var (host, bar) = await BarOnAsync(WorkspacePageKeys.History, true);
        using var owner = host;
        var before = RestingX(bar);

        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0) with { ChangeCount = 12 });
        await LayOutAsync(bar);

        Assert.True(RestingX(bar) > before, "The History tab moved right and so did its underline.");
        Assert.False(Sliding(bar), "A layout change is not a switch, so it does not slide.");
        AssertUnder(bar, "HistoryTab");
    });
}
