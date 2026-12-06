using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Palette;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace cGitDiff.Tests.Shell;

/// <summary>The search box takes the middle of the command bar: centred on the bar while it fits, never over its neighbours.</summary>
public sealed class ShellCommandBarSearchLayoutTests
{
    private const double Preferred = 360;
    private const double Minimum = 160;

    [Fact]
    public void WithRoomOnBothSides_TheBoxTakesItsWidth_CentredOnTheBar()
    {
        Assert.Equal(new ShellCommandBarSearchLayout(120, 360), ShellCommandBarSearchLayout.Fit(600, 300, Preferred, Minimum));
    }

    [Fact]
    public void WhenOneSideIsShort_TheBoxNarrowsToStayCentred()
    {
        Assert.Equal(new ShellCommandBarSearchLayout(0, 240), ShellCommandBarSearchLayout.Fit(500, 120, Preferred, Minimum));
    }

    [Fact]
    public void BelowTheMinimum_TheBoxKeepsTheMinimum_AndMovesOffCentre_InsideTheFreeSpace()
    {
        Assert.Equal(new ShellCommandBarSearchLayout(0, 160), ShellCommandBarSearchLayout.Fit(400, 50, Preferred, Minimum));
        Assert.Equal(new ShellCommandBarSearchLayout(240, 160), ShellCommandBarSearchLayout.Fit(400, 380, Preferred, Minimum));
    }

    [Fact]
    public void InLessSpaceThanTheMinimum_TheBoxFillsWhatThereIs_AndVanishesWithoutAny()
    {
        Assert.Equal(new ShellCommandBarSearchLayout(0, 100), ShellCommandBarSearchLayout.Fit(100, 400, Preferred, Minimum));
        Assert.Equal(new ShellCommandBarSearchLayout(0, 0), ShellCommandBarSearchLayout.Fit(-20, 400, Preferred, Minimum));
    }

    [Fact]
    public void AFractionalCentre_LandsOnWholePixels()
    {
        Assert.Equal(new ShellCommandBarSearchLayout(120, 360), ShellCommandBarSearchLayout.Fit(601, 300.5, Preferred, Minimum));
    }
}

/// <summary>The search box in the real command bar, laid out unshown at a narrow and a wide window.</summary>
[Collection(WpfCollection.Name)]
public sealed class ShellCommandBarSearchViewTests : IDisposable
{
    private const double LayoutHeight = 800;
    private const double WideWidth = 1400;
    private const double NarrowWidth = 800;
    private const double OnePixel = 1;
    private const int ManyChanges = 128;

    private readonly WpfAppFixture wpf;

    public ShellCommandBarSearchViewTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static async Task LayOutAsync(FrameworkElement element, double width)
    {
        element.Measure(new Size(width, LayoutHeight));
        element.Arrange(new Rect(0, 0, width, LayoutHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }

    private static Rect Bounds(FrameworkElement element, FrameworkElement ancestor)
    {
        return element.TransformToVisual(ancestor).TransformBounds(new Rect(element.RenderSize));
    }

    private static double Resource(string key) => (double)Application.Current.FindResource(key);

    [Theory]
    [InlineData(NarrowWidth)]
    [InlineData(WideWidth)]
    public Task TheBox_IsCentredOnTheBar_BetweenTheTabsAndTheSyncButtons(double width) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 2, 3) with { ChangeCount = ManyChanges });
        var bar = new ShellCommandBar { DataContext = host.CommandBar };

        await LayOutAsync(bar, width);

        var box = Bounds(bar.SearchAnchor, bar);
        Assert.True(box.Left >= Bounds((FrameworkElement)bar.FindName("HistoryTab"), bar).Right, "The box is right of the tabs.");
        Assert.True(box.Right <= Bounds((FrameworkElement)bar.FindName("SyncSlot"), bar).Left, "The box is left of the sync buttons.");
        Assert.InRange(box.Left + (box.Width / 2), (width / 2) - OnePixel, (width / 2) + OnePixel);
        Assert.InRange(box.Width, Resource("ShellSearchBoxMinWidth"), Resource("ShellSearchBoxWidth"));
        Assert.Equal(Resource("ControlHeight"), box.Height);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task AtAWideWindow_TheBoxHasItsFullWidth_NarrowerThanThePalette() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        var bar = new ShellCommandBar { DataContext = host.CommandBar };

        await LayOutAsync(bar, WideWidth);

        Assert.Equal(Resource("ShellSearchBoxWidth"), bar.SearchAnchor.ActualWidth);
        Assert.True(bar.SearchAnchor.ActualWidth < Resource("PaletteWidth"), "The box is smaller than the palette it opens.");
    });

    [Fact]
    public Task WithoutARepository_TheBoxStaysRightOfOpenCloneAndInit() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        var bar = new ShellCommandBar { DataContext = host.CommandBar };

        await LayOutAsync(bar, NarrowWidth);

        var box = Bounds(bar.SearchAnchor, bar);
        Assert.True(box.Left >= Bounds((FrameworkElement)bar.FindName("InitRepositoryButton"), bar).Right, "The box is right of the repository actions.");
        Assert.True(box.Right <= Bounds(bar.MenuAnchor, bar).Left, "The box is left of the menu button.");
        Assert.True(box.Width >= Resource("ShellSearchBoxMinWidth"));
    });

    [Fact]
    public Task TheBox_LooksLikeAFieldWithAGlyphAndAWatermark_AndClickingItOpensGoTo() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        var requested = new List<PaletteMode>();
        host.Launcher.OpenRequested += (_, mode) => requested.Add(mode);
        var bar = new ShellCommandBar { DataContext = host.CommandBar };
        await LayOutAsync(bar, WideWidth);
        var box = Assert.IsType<Wpf.Ui.Controls.Button>(bar.SearchAnchor);

        Assert.Equal(ControlAppearance.Secondary, box.Appearance);
        Assert.Contains(Descendants<SymbolIcon>(box), icon => icon.Symbol == SymbolRegular.Search24);
        var watermark = Descendants<TextBlock>(box).Single(text => text.Text == "Search files, commits, branches and commands");
        Assert.Equal(((SolidColorBrush)Application.Current.FindResource("T3Brush")).Color, ((SolidColorBrush)watermark.Foreground).Color);
        Assert.StartsWith("Search files, commits, branches and commands", Assert.IsType<string>(box.ToolTip), StringComparison.Ordinal);

        var invoke = (IInvokeProvider)new ButtonAutomationPeer(box).GetPattern(PatternInterface.Invoke);
        invoke.Invoke();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);

        Assert.Equal([PaletteMode.GoTo], requested);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task TheStatusBar_NoLongerHasASearchButton() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        host.Workspace.Focus(ShellSnapshots.Repo);
        var bar = new ShellStatusBar { DataContext = host.StatusBar };

        await LayOutAsync(bar, WideWidth);

        Assert.DoesNotContain(Descendants<SymbolIcon>(bar), icon => icon.Symbol == SymbolRegular.Search24);
    });

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var inner in Descendants<T>(child))
            {
                yield return inner;
            }
        }
    }
}
