using System.Windows.Controls;
using System.Windows.Media;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Stash;

/// <summary>A toss test at another DPI must not change the DPI that every visual made after it starts with.</summary>
[Collection(WpfCollection.Name)]
public sealed class StashTossDpiTests : IDisposable
{
    private const double ScaledDpi = 1.25;
    private const double DefaultDpi = 1;

    private readonly WpfAppFixture wpf;

    public StashTossDpiTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task A_scaled_toss_test_leaves_every_visual_made_later_at_the_default_dpi() => wpf.RunAsync(() =>
    {
        var scaled = new DrawingVisual();
        StashTossDpi.Apply(scaled, ScaledDpi);

        var fresh = new DrawingVisual();
        var freshElement = new Border();

        Assert.Equal(ScaledDpi, VisualTreeHelper.GetDpi(scaled).DpiScaleX);
        Assert.Equal(DefaultDpi, VisualTreeHelper.GetDpi(fresh).DpiScaleX);
        Assert.Equal(DefaultDpi, VisualTreeHelper.GetDpi(freshElement).DpiScaleX);
    });
}
