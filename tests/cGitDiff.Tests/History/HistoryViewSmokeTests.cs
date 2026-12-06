using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using cGitDiff.History;
using cGitDiff.Tests.App;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.History;

[Collection(WpfCollection.Name)]
public sealed class HistoryViewSmokeTests
{
    private const double LayoutWidth = 1280;
    private const double LayoutHeight = 800;

    private readonly WpfAppFixture wpf;

    public HistoryViewSmokeTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Theory]
    [InlineData(typeof(HistoryPage))]
    [InlineData(typeof(HistoryDetailsPane))]
    [InlineData(typeof(HistoryTagDialogContent))]
    public Task Each_history_view_lays_out_without_a_binding_or_resource_error(Type viewType) => wpf.RunAsync(async () =>
    {
        using var trace = AppTraceCollector.Start();
        using var app = new AppTestComposition();
        using var scope = app.Provider.CreateScope();

        var view = (UIElement)ActivatorUtilities.CreateInstance(scope.ServiceProvider, viewType);
        view.Measure(new Size(LayoutWidth, LayoutHeight));
        view.Arrange(new Rect(0, 0, LayoutWidth, LayoutHeight));
        view.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);

        Assert.True(trace.Messages.Count == 0, string.Join(Environment.NewLine, trace.Messages));
    });
}
