using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Support;
using cGitDiff.Themes;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Shell;

/// <summary>Reads the drawing the real shell window recorded: the accent underline is under the active tab only, in both themes.</summary>
[Collection(WpfCollection.Name)]
public sealed class ShellWindowTabUnderlineRenderTests : IDisposable
{
    private const double WindowWidth = 1280;
    private const double WindowHeight = 800;
    private const double Tolerance = 0.01;

    private readonly WpfAppFixture wpf;

    public ShellWindowTabUnderlineRenderTests(WpfAppFixture wpf)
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

    private static Rect TabRect(ShellCommandBar bar, FrameworkElement layer, string tabName)
    {
        var tab = (FrameworkElement)bar.FindName(tabName);
        return tab.TransformToVisual(layer).TransformBounds(new Rect(0, 0, tab.ActualWidth, tab.ActualHeight));
    }

    // The underline is the layer's only accent shape; it spans the active tab inside its inset, sits on the bottom edge and is front-most.
    private static void AssertUnderlineUnder(ShellCommandBar bar, string activeTab, string otherTab)
    {
        var layer = (FrameworkElement)bar.FindName("TabIndicatorLayer");
        var inset = (Thickness)Application.Current.FindResource("ViewTabIndicatorMargin");
        var thickness = (double)Application.Current.FindResource("ViewTabIndicatorHeight");
        var accent = (Brush)Application.Current.FindResource("AccentBrush");
        Rect active = TabRect(bar, layer, activeTab);
        Rect other = TabRect(bar, layer, otherTab);

        RecordedShape underline = Assert.Single(DrawingRecording.Of(layer).PaintedWith(accent));

        Assert.Equal(active.Left + inset.Left, underline.Bounds.Left, Tolerance);
        Assert.Equal(active.Right - inset.Right, underline.Bounds.Right, Tolerance);
        Assert.Equal(layer.ActualHeight, underline.Bounds.Bottom, Tolerance);
        Assert.Equal(thickness, underline.Bounds.Height, Tolerance);
        Assert.False(underline.Bounds.IntersectsWith(other));

        Point middle = layer.TransformToVisual(bar).Transform(new Point(underline.Bounds.Left + (underline.Bounds.Width / 2), underline.Bounds.Top + (underline.Bounds.Height / 2)));
        RecordedShape front = DrawingRecording.Of(bar).Shapes.Last(shape => shape.Contains(middle));
        Assert.True(front.IsPaintedWith(accent), "Something is drawn over the underline.");
    }

    [Theory]
    [InlineData(ThemePreference.Light)]
    [InlineData(ThemePreference.Dark)]
    public Task TheUnderlineIsDrawnUnderTheActiveTabOnly_AfterEachSwitch_InTheTheme(ThemePreference preference) => wpf.RunAsync(async () =>
    {
        using var repo = TempRepo.Init();
        repo.CommitFile("a.txt", "one\n", "first");
        using var app = new AppTestComposition();
        app.Provider.GetRequiredService<IThemeService>().SetPreference(preference);
        using var scope = app.Provider.CreateScope();
        var window = scope.ServiceProvider.GetRequiredService<ShellWindow>();
        try
        {
            await scope.ServiceProvider.GetRequiredService<IWorkspace>().SwitchToAsync(repo.Path, CancellationToken.None);
            var navigator = scope.ServiceProvider.GetRequiredService<IWorkspaceNavigator>();
            var bar = (ShellCommandBar)window.FindName("CommandBar");
            MotionScope.SetAnimationsOn(bar, false);
            window.ApplyTemplate();
            var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);

            await navigator.NavigateAsync(WorkspacePageKeys.Changes, null);
            await LayOutAsync(root);
            AssertUnderlineUnder(bar, "ChangesTab", "HistoryTab");

            await navigator.NavigateAsync(WorkspacePageKeys.History, null);
            await LayOutAsync(root);
            AssertUnderlineUnder(bar, "HistoryTab", "ChangesTab");
        }
        finally
        {
            window.Close();
        }
    });
}
