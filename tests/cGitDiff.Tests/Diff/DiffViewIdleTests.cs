using System.Text;
using System.Windows;
using System.Windows.Threading;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Diff;

/// <summary>A diff view that scrolls to its first change must come to rest; a loop there would burn a core in the shipped app.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffViewIdleTests : IDisposable
{
    private const double HostWidth = 1100;
    private const double HostHeight = 700;
    private const int ContextLines = 3;
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(10);

    private readonly WpfAppFixture wpf;
    private readonly DiffViewModelHarness harness = new();

    public DiffViewIdleTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        harness.Dispose();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Theory]
    [InlineData(10, 5, DiffViewMode.Inline)]
    [InlineData(10, 5, DiffViewMode.Split)]
    [InlineData(40, 20, DiffViewMode.Inline)]
    [InlineData(40, 20, DiffViewMode.Split)]
    [InlineData(10, 2, DiffViewMode.Inline)]
    [InlineData(10, 2, DiffViewMode.Split)]
    public async Task A_read_only_diff_reaches_context_idle_after_the_first_scroll(int fileLines, int changedLine, DiffViewMode mode)
    {
        harness.Diffs.Response = OneChange(fileLines, changedLine);
        harness.ViewModel.IsReadOnly = true;
        harness.ViewModel.Mode = mode;
        await harness.ViewModel.LoadAsync(harness.Staged with { Path = DiffSamples.Path }, CancellationToken.None);

        Task repro = wpf.RunAsync(async () =>
        {
            LayOut(new DiffView { DataContext = harness.ViewModel });
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        });

        Task winner = await Task.WhenAny(repro, Task.Delay(IdleTimeout));
        Assert.True(ReferenceEquals(repro, winner), $"Yield(ContextIdle) never completed for line {changedLine} of {fileLines} ({mode}); something keeps re-posting.");
        await repro;
        await AssertReachesIdleAsync($"line {changedLine} of {fileLines} ({mode})");
    }

    [Theory]
    [InlineData(DiffViewMode.Inline)]
    [InlineData(DiffViewMode.Split)]
    public async Task A_diff_taller_than_the_view_scrolls_to_its_first_change_once_and_comes_to_rest(DiffViewMode mode)
    {
        harness.Diffs.Response = DiffSamples.LargeFullContext(2_000);
        harness.ViewModel.IsReadOnly = true;
        harness.ViewModel.Mode = mode;
        await harness.ViewModel.LoadAsync(harness.Staged, CancellationToken.None);
        DiffView? view = null;

        await wpf.RunAsync(() => LayOut(view = new DiffView { DataContext = harness.ViewModel }));

        await AssertReachesIdleAsync($"a tall diff ({mode})");
        (double primary, double secondary, double largest) = await wpf.RunAsync(() =>
        {
            var host = (DiffTextHost)view!.FindName("TextHost");
            double max = host.PrimaryPane!.ExtentHeight - host.PrimaryPane.ViewportHeight;
            return (host.PrimaryPane.VerticalOffset, host.SecondaryPane?.VerticalOffset ?? host.PrimaryPane.VerticalOffset, max);
        });
        Assert.InRange(primary, 1, largest);
        Assert.Equal(primary, secondary);
    }

    [Fact]
    public async Task A_short_diff_never_asks_the_panes_for_an_offset_past_the_end()
    {
        harness.Diffs.Response = OneChange(40, 20);
        harness.ViewModel.IsReadOnly = true;
        harness.ViewModel.Mode = DiffViewMode.Split;
        await harness.ViewModel.LoadAsync(harness.Staged, CancellationToken.None);
        DiffView? view = null;

        await wpf.RunAsync(() => LayOut(view = new DiffView { DataContext = harness.ViewModel }));

        await AssertReachesIdleAsync("a short split diff");
        double[] offsets = await wpf.RunAsync(() =>
        {
            var host = (DiffTextHost)view!.FindName("TextHost");
            return new[] { host.PrimaryPane!.VerticalOffset, host.SecondaryPane!.VerticalOffset };
        });
        Assert.Equal([0d, 0d], offsets);
    }

    [Fact]
    public async Task Switching_between_inline_and_split_rebuilds_the_panes_and_still_reaches_context_idle()
    {
        harness.Diffs.Response = OneChange(40, 20);
        harness.ViewModel.IsReadOnly = true;
        harness.ViewModel.Mode = DiffViewMode.Split;
        await harness.ViewModel.LoadAsync(harness.Staged, CancellationToken.None);
        DiffView? view = null;
        await wpf.RunAsync(() => LayOut(view = new DiffView { DataContext = harness.ViewModel }));
        await AssertReachesIdleAsync("the split view");

        await wpf.RunAsync(() =>
        {
            harness.ViewModel.SetModeCommand.Execute(DiffViewMode.Inline);
            LayOut(view!);
        });
        await AssertReachesIdleAsync("after switching to inline");

        await wpf.RunAsync(() =>
        {
            harness.ViewModel.SetModeCommand.Execute(DiffViewMode.Split);
            LayOut(view!);
        });
        await AssertReachesIdleAsync("after switching back to split");
    }

    private async Task AssertReachesIdleAsync(string what)
    {
        Task idle = wpf.Dispatcher.InvokeAsync(
            () =>
            {
            },
            DispatcherPriority.ContextIdle).Task;
        Task winner = await Task.WhenAny(idle, Task.Delay(IdleTimeout));
        Assert.True(ReferenceEquals(idle, winner), $"The dispatcher never reached ContextIdle for {what}; something keeps re-posting.");
    }

    private static void LayOut(UIElement element)
    {
        element.Measure(new Size(HostWidth, HostHeight));
        element.Arrange(new Rect(0, 0, HostWidth, HostHeight));
        element.UpdateLayout();
    }

    /// <summary>A diff of one changed line, with the three lines of context git shows around it.</summary>
    private static DiffFile OneChange(int fileLines, int changedLine)
    {
        int first = Math.Max(1, changedLine - ContextLines);
        int last = Math.Min(fileLines, changedLine + ContextLines);
        int count = last - first + 1;
        var lines = new List<string> { "diff --git a/f.txt b/f.txt", "index 1111111..2222222 100644", "--- a/f.txt", "+++ b/f.txt", $"@@ -{first},{count} +{first},{count} @@" };

        for (int i = first; i <= last; i++)
        {
            if (i == changedLine)
            {
                lines.Add($"-line {i}");
                lines.Add($"+LINE {i}");
            }
            else
            {
                lines.Add($" line {i}");
            }
        }

        return DiffGitParser.Parse(Encoding.UTF8.GetBytes(DiffTestKit.Join([.. lines]))).Single();
    }
}
