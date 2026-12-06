using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using cGitDiff.Palette;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;
using cGitDiff.Themes;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Palette;

/// <summary>The open card sits over the search box with its query bar on the box's centre line, inside the window, and grows out of the box where it sits.</summary>
public sealed class PalettePlacementTests
{
    private const double CardWidth = 620;
    private const double QueryCenter = 23;
    private const double Edge = 8;

    private static readonly Size Window = new(1280, 800);

    [Fact]
    public void TheCard_IsCentredOnTheBox_WithTheQueryBarOnTheBoxCentreLine_AndGrowsFromTheBox()
    {
        var box = new Rect(460, 46, 360, 32);

        Assert.Equal(new PalettePlacement(330, 39, 620, new Rect(130, 7, 360, 32)), PalettePlacement.Anchored(Window, box, CardWidth, QueryCenter, Edge));
    }

    [Fact]
    public void ABoxNearAnEdge_KeepsTheWholeCardInsideTheWindow()
    {
        Assert.Equal(new PalettePlacement(8, 39, 620, new Rect(12, 7, 200, 32)), PalettePlacement.Anchored(Window, new Rect(20, 46, 200, 32), CardWidth, QueryCenter, Edge));
        Assert.Equal(new PalettePlacement(652, 39, 620, new Rect(448, 7, 160, 32)), PalettePlacement.Anchored(Window, new Rect(1100, 46, 160, 32), CardWidth, QueryCenter, Edge));
    }

    [Fact]
    public void ANarrowWindow_ShrinksTheCardToFitBetweenTheEdges()
    {
        Assert.Equal(new PalettePlacement(8, 39, 484, new Rect(142, 7, 200, 32)), PalettePlacement.Anchored(new Size(500, 600), new Rect(150, 46, 200, 32), CardWidth, QueryCenter, Edge));
    }

    [Fact]
    public void ABoxAtTheVeryTop_NeverPushesTheCardAboveTheWindow()
    {
        Assert.Equal(0, PalettePlacement.Anchored(Window, new Rect(460, 0, 360, 20), CardWidth, QueryCenter, Edge).Top);
    }

    [Fact]
    public void WithoutABox_TheCardIsCentredAtTheGivenTop_AndHasNothingToGrowOutOf()
    {
        Assert.Equal(new PalettePlacement(330, 52, 620, null), PalettePlacement.Centered(Window, CardWidth, 52, Edge));
    }
}

/// <summary>Whoever opens the palette, it dims the window and grows out of the command bar search box; laid out unshown.</summary>
[Collection(WpfCollection.Name)]
public sealed class PaletteOverlayAnchorTests : IDisposable
{
    private const double WindowWidth = 1280;
    private const double WindowHeight = 800;
    private const double NarrowerWindowWidth = 900;
    private const double OnePixel = 1;
    private const double Hidden = 0;
    private const double Shown = 1;

    private readonly WpfAppFixture wpf;

    public PaletteOverlayAnchorTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static void LayOut(FrameworkElement root)
    {
        LayOut(root, WindowWidth);
    }

    private static void LayOut(FrameworkElement root, double width)
    {
        root.Measure(new Size(width, WindowHeight));
        root.Arrange(new Rect(0, 0, width, WindowHeight));
        root.UpdateLayout();
    }

    private static void AssertWithinAPixel(Rect expected, Rect actual)
    {
        Assert.InRange(actual.Left, expected.Left - OnePixel, expected.Left + OnePixel);
        Assert.InRange(actual.Top, expected.Top - OnePixel, expected.Top + OnePixel);
        Assert.InRange(actual.Width, expected.Width - OnePixel, expected.Width + OnePixel);
        Assert.InRange(actual.Height, expected.Height - OnePixel, expected.Height + OnePixel);
    }

    private static Rect Bounds(FrameworkElement element, FrameworkElement ancestor)
    {
        return element.TransformToVisual(ancestor).TransformBounds(new Rect(element.RenderSize));
    }

    private static double CenterX(Rect rect) => rect.Left + (rect.Width / 2);

    private static double CenterY(Rect rect) => rect.Top + (rect.Height / 2);

    private static T Named<T>(FrameworkElement scope, string name) => Assert.IsAssignableFrom<T>(scope.FindName(name));

    // The query bar is on the box's centre line, the card centred on the box at the palette width, and the smoke covers the whole window.
    private static void AssertAnchored(FrameworkElement root, ShellCommandBar bar, PaletteOverlay overlay)
    {
        var box = Bounds(bar.SearchAnchor, root);
        var card = Named<Border>(overlay, "Card");
        var scrim = Named<Border>(overlay, "Scrim");
        var query = Bounds(Named<FrameworkElement>(overlay, "QueryBox"), root);
        Assert.InRange(CenterY(query), CenterY(box) - OnePixel, CenterY(box) + OnePixel);
        Assert.InRange(CenterX(Bounds(card, root)), CenterX(box) - OnePixel, CenterX(box) + OnePixel);
        Assert.Equal((double)Application.Current.FindResource("PaletteWidth"), (double)card.GetAnimationBaseValue(FrameworkElement.WidthProperty));
        AssertAtRest(overlay);
        Assert.Equal(((SolidColorBrush)Application.Current.FindResource("SmokeBrush")).Color, ((SolidColorBrush)scrim.Background).Color);
        Assert.Equal(Bounds((FrameworkElement)overlay.Parent, root), Bounds(scrim, root));
    }

    // Whole, unclipped and fully shown, and the card casts its own shadow again.
    private static void AssertAtRest(PaletteOverlay overlay)
    {
        var card = Named<Border>(overlay, "Card");
        Assert.Null(card.Clip);
        Assert.Same(Application.Current.FindResource("ShadowDlgEffect"), card.Effect);
        Assert.Null(Named<UIElement>(overlay, "CardFrame").Effect);
        Assert.Equal(Shown, Named<UIElement>(overlay, "CardContent").Opacity);
        Assert.Equal(Shown, Named<UIElement>(overlay, "Scrim").Opacity);
    }

    // The window's rows: title bar, command bar, the rest; the palette spans them all as it does in the shell window.
    private static Grid MiniShell(ShellCommandBar bar, PaletteOverlay overlay)
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength((double)Application.Current.FindResource("TitleBarHeight")) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(bar, 1);
        Grid.SetRowSpan(overlay, root.RowDefinitions.Count);
        root.Children.Add(bar);
        root.Children.Add(overlay);
        return root;
    }

    private static PaletteViewModel Palette(ShellTestHost host)
    {
        var registry = new PaletteCommandRegistry([new FakePaletteSource(new PaletteCommand("a.one", "Open repository", "Repository", new CountingCommand(), true))]);
        return new PaletteViewModel(host.Launcher, registry, host.Gate, host.Workspace, new PaletteGoToIndex(host.Workspace, host.GitClient, null!), new FakeLogService(), new FakeNavigator(), host.Settings.Store);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task InTheShellWindow_ThePaletteSitsOnTheSearchBox_AndDimsTheWindow_WhoeverOpensIt(bool fromTheBox) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();
        var window = scope.ServiceProvider.GetRequiredService<ShellWindow>();
        try
        {
            window.ApplyTemplate();
            var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
            var bar = Named<ShellCommandBar>(window, "CommandBar");
            var overlay = Named<PaletteOverlay>(window, "PaletteHost");
            MotionScope.SetAnimationsOn(window, false);
            LayOut(root);
            Assert.Same(bar.SearchAnchor, overlay.Anchor);

            // The box opens Go to; the shortcuts and the other callers go through the launcher, here with the command list.
            if (fromTheBox)
            {
                ((ShellViewModel)window.DataContext).CommandBar.SearchCommand.Execute(null);
            }
            else
            {
                scope.ServiceProvider.GetRequiredService<IPaletteLauncher>().Open(PaletteMode.Commands);
            }

            LayOut(root);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);

            AssertAnchored(root, bar, overlay);
        }
        finally
        {
            window.Close();
        }

        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task WhileMotionIsOn_TheCardGrowsOutOfTheBox_AndTheSmokeFadesIn() => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var host = new ShellTestHost();
        var bar = new ShellCommandBar { DataContext = host.CommandBar };
        var overlay = new PaletteOverlay { DataContext = Palette(host), Anchor = bar.SearchAnchor };
        var root = MiniShell(bar, overlay);
        LayOut(root);

        host.CommandBar.SearchCommand.Execute(null);
        LayOut(root);

        var card = Named<Border>(overlay, "Card");
        var content = Named<UIElement>(overlay, "CardContent");
        var scrim = Named<Border>(overlay, "Scrim");
        Assert.True(overlay.HasAnimatedProperties, "The card grows out of the box.");
        Assert.True(content.HasAnimatedProperties, "The rows fade in.");
        Assert.True(scrim.HasAnimatedProperties, "The smoke fades in.");
        Assert.False(card.HasAnimatedProperties, "Nothing that lays the card out moves, so no frame lays it out again.");
        Assert.False(Named<TranslateTransform>(overlay, "CardShift").HasAnimatedProperties);

        // The first frame already shows the box rather than the open card: the card is clipped to the box, and neither the rows nor the smoke show yet.
        var clip = Assert.IsType<RectangleGeometry>(card.Clip);
        AssertWithinAPixel(Bounds(bar.SearchAnchor, root), card.TransformToVisual(root).TransformBounds(clip.Rect));
        Assert.Equal(Hidden, content.Opacity);
        Assert.Equal(Hidden, scrim.Opacity);

        // The clip would cut off the card's own shadow, so the frame around it casts the shadow meanwhile.
        Assert.Null(card.Effect);
        Assert.Same(Application.Current.FindResource("ShadowDlgEffect"), Named<UIElement>(overlay, "CardFrame").Effect);

        // Where a finished opening leaves the card: the animations end on the resting values.
        overlay.BeginAnimation(PaletteOverlay.GrowthProperty, null);
        content.BeginAnimation(UIElement.OpacityProperty, null);
        scrim.BeginAnimation(UIElement.OpacityProperty, null);
        LayOut(root);
        AssertAnchored(root, bar, overlay);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        Assert.Empty(trace.Messages);
    });

    [Fact]
    public Task AResizeWhileTheCardGrows_MovesItStraightToItsNewPlace() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        var bar = new ShellCommandBar { DataContext = host.CommandBar };
        var overlay = new PaletteOverlay { DataContext = Palette(host), Anchor = bar.SearchAnchor };
        var root = MiniShell(bar, overlay);
        LayOut(root);
        host.CommandBar.SearchCommand.Execute(null);
        LayOut(root);

        LayOut(root, NarrowerWindowWidth);

        Assert.False(overlay.HasAnimatedProperties);
        Assert.False(Named<UIElement>(overlay, "CardContent").HasAnimatedProperties);
        Assert.False(Named<Border>(overlay, "Scrim").HasAnimatedProperties);
        AssertAtRest(overlay);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    });

    [Fact]
    public Task TheGrowCurve_StartsSoftly_AndIsMostOfTheWayThereByHalfTime() => wpf.RunAsync(() =>
    {
        var ease = Assert.IsAssignableFrom<IEasingFunction>(Application.Current.FindResource("PaletteGrowEase"));

        Assert.InRange(ease.Ease(0.05), 0, 0.05);
        Assert.InRange(ease.Ease(0.5), 0.85, 1);
    });

    [Fact]
    public Task WhileMotionIsOff_TheCardOpensInPlace() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        var bar = new ShellCommandBar { DataContext = host.CommandBar };
        var overlay = new PaletteOverlay { DataContext = Palette(host), Anchor = bar.SearchAnchor };
        var root = MiniShell(bar, overlay);
        MotionScope.SetAnimationsOn(root, false);
        LayOut(root);

        host.Launcher.Open(PaletteMode.Commands);
        LayOut(root);

        Assert.False(overlay.HasAnimatedProperties);
        Assert.False(Named<Border>(overlay, "Card").HasAnimatedProperties);
        Assert.False(Named<UIElement>(overlay, "CardContent").HasAnimatedProperties);
        Assert.False(Named<TranslateTransform>(overlay, "CardShift").HasAnimatedProperties);
        Assert.False(Named<Border>(overlay, "Scrim").HasAnimatedProperties);
        AssertAnchored(root, bar, overlay);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    });

    [Fact]
    public Task WithoutAnAnchor_TheCardDropsInCentredBelowTheTitleBar() => wpf.RunAsync(async () =>
    {
        using var host = new ShellTestHost();
        var overlay = new PaletteOverlay { DataContext = Palette(host) };
        host.Launcher.Open(PaletteMode.Commands);

        LayOut(overlay);

        // It has no box to grow out of, so it starts a little higher and unseen, and fades in as it drops.
        var card = Named<Border>(overlay, "Card");
        var shift = Named<TranslateTransform>(overlay, "CardShift");
        Assert.False(overlay.HasAnimatedProperties, "Nothing grows without a box.");
        Assert.Null(card.Clip);
        Assert.Equal(Hidden, card.Opacity);
        Assert.Equal((double)Application.Current.FindResource("PaletteEnterOffset"), shift.Y);

        // Where a finished entrance leaves the card.
        card.BeginAnimation(UIElement.OpacityProperty, null);
        shift.BeginAnimation(TranslateTransform.YProperty, null);
        var bounds = Bounds(card, overlay);
        Assert.Equal(Shown, card.Opacity);
        Assert.Equal(((Thickness)Application.Current.FindResource("PaletteMargin")).Top, bounds.Top);
        Assert.InRange(CenterX(bounds), (WindowWidth / 2) - OnePixel, (WindowWidth / 2) + OnePixel);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    });
}
