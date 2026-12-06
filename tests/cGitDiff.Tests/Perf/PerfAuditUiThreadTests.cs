using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using cGitDiff.History;
using cGitDiff.Settings;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Perf;

/// <summary>Opening the History page on the 100,000-commit repository, as the real container wires it, costs the UI thread little; the page is laid out and drawn off screen and never shown.</summary>
[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class PerfAuditUiThreadTests
{
    private const double PageWidth = 1280;
    private const double PageHeight = 800;
    private const int RenderPixels = 96;
    private const int FirstPageRows = 400;
    private const int PollMilliseconds = 25;
    private static readonly TimeSpan UiWorkLimit = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan SizeCostLimit = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan SettleLimit = TimeSpan.FromSeconds(60);

    private readonly WpfAppFixture wpf;
    private readonly HugeRepoFixture huge;
    private readonly ITestOutputHelper output;

    public PerfAuditUiThreadTests(WpfAppFixture wpf, HugeRepoFixture huge, ITestOutputHelper output)
    {
        this.wpf = wpf;
        this.huge = huge;
        this.output = output;
    }

    [Fact]
    public async Task Opening_the_Graph_on_100k_commits_costs_the_UI_thread_at_most_300_ms()
    {
        using TempRepo tiny = TinyRepo();
        PerfUiThreadReport small = await MedianAsync(tiny.Path, HistoryViewKind.Graph, history => history.Rows.Count > history.Rows.LeadingRows);
        PerfUiThreadReport report = await MedianAsync(huge.RepoPath, HistoryViewKind.Graph, history => history.Rows.Count >= FirstPageRows);

        Report("History Graph first page on 100k", report, small);
        AssertCosts(report, small, "the Graph");
    }

    [Fact]
    public async Task Opening_Global_on_100k_commits_and_letting_it_load_fully_costs_the_UI_thread_at_most_300_ms()
    {
        using TempRepo tiny = TinyRepo();
        PerfUiThreadReport small = await MedianAsync(tiny.Path, HistoryViewKind.Global, history => history.GlobalContent is HistoryGlobalViewModel { Layout.IsComplete: true, IsLoading: false });
        PerfUiThreadReport report = await MedianAsync(huge.RepoPath, HistoryViewKind.Global, history => history.GlobalContent is HistoryGlobalViewModel { Layout.IsComplete: true, IsLoading: false });

        Report("History Global open and full load on 100k", report, small);
        AssertCosts(report, small, "Global");
    }

    private static TempRepo TinyRepo()
    {
        TempRepo repo = TempRepo.Init();
        repo.CommitFile("a.txt", "one" + Environment.NewLine, "first");
        repo.CommitFile("a.txt", "two" + Environment.NewLine, "second");
        return repo;
    }

    private void Report(string name, PerfUiThreadReport report, PerfUiThreadReport small)
    {
        output.WriteLine($"{name}: UI thread busy {report.Busy.TotalMilliseconds:F1} ms in {report.Operations} operations, longest {report.Longest.TotalMilliseconds:F1} ms (limit {UiWorkLimit.TotalMilliseconds:F0} ms); the same page on a 2-commit repository {small.Busy.TotalMilliseconds:F1} ms, so the repository size costs {(report.Busy - small.Busy).TotalMilliseconds:F1} ms (limit {SizeCostLimit.TotalMilliseconds:F0} ms)");
    }

    private static void AssertCosts(PerfUiThreadReport report, PerfUiThreadReport small, string what)
    {
        Assert.True(report.Busy <= UiWorkLimit, $"The UI thread was busy {report.Busy.TotalMilliseconds:F1} ms opening {what}.");
        Assert.True(report.Busy - small.Busy <= SizeCostLimit, $"The size of the repository cost the UI thread {(report.Busy - small.Busy).TotalMilliseconds:F1} ms opening {what}.");
    }

    private async Task<PerfUiThreadReport> MedianAsync(string repositoryPath, HistoryViewKind kind, Func<HistoryViewModel, bool> isSettled)
    {
        await OpenOnceAsync(repositoryPath, kind, isSettled);
        var samples = new List<PerfUiThreadReport>();

        for (int run = 0; run < PerfMeasure.MeasuredRuns; run++)
        {
            samples.Add(await OpenOnceAsync(repositoryPath, kind, isSettled));
        }

        string all = string.Join(", ", samples.Select(sample => $"{sample.Busy.TotalMilliseconds:F1}"));
        output.WriteLine($"{kind} busy samples [{all}] ms");
        return samples.OrderBy(sample => sample.Busy).ElementAt(samples.Count / 2);
    }

    private async Task<PerfUiThreadReport> OpenOnceAsync(string repositoryPath, HistoryViewKind kind, Func<HistoryViewModel, bool> isSettled)
    {
        PerfAppSession session = await wpf.RunTaskAsync(() => PerfAppSession.OpenAsync(repositoryPath));
        HistoryViewModel history = null!;
        HistoryPage page = null!;

        try
        {
            await wpf.RunAsync(() =>
            {
                session.Services.GetRequiredService<ISettingsStore>().Update<HistorySettings>(current => current with { DefaultView = kind });
                history = session.Create<HistoryViewModel>();
            });

            using var meter = PerfUiThreadMeter.Start(wpf.Dispatcher);
            await wpf.RunTaskAsync(async () =>
            {
                page = new HistoryPage { DataContext = history };
                await LayOutAsync(page);
                await history.ActivateAsync(null, CancellationToken.None);
                await LayOutAsync(page);
                return 0;
            });

            await WaitUntilSettledAsync(history, isSettled);
            await wpf.RunTaskAsync(async () =>
            {
                await LayOutAsync(page);
                Render(page);
                return 0;
            });

            return meter.Report();
        }
        finally
        {
            await wpf.RunAsync(() =>
            {
                history?.Dispose();
                session.Dispose();
            });
        }
    }

    private async Task WaitUntilSettledAsync(HistoryViewModel history, Func<HistoryViewModel, bool> isSettled)
    {
        DateTime limit = DateTime.UtcNow + SettleLimit;

        while (!await wpf.RunAsync(() => isSettled(history)))
        {
            Assert.True(DateTime.UtcNow < limit, "The page did not settle in time.");
            await Task.Delay(PollMilliseconds);
        }
    }

    private static async Task LayOutAsync(FrameworkElement element)
    {
        element.Measure(new Size(PageWidth, PageHeight));
        element.Arrange(new Rect(0, 0, PageWidth, PageHeight));
        element.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        element.UpdateLayout();
    }

    // The time of drawing the page is part of what is measured, so a session that draws nothing must fail instead of passing on a cost that was never paid.
    private static void Render(FrameworkElement element)
    {
        Assert.True(PerfRasterProbe.Draws(), "WPF draws nothing in this session, so the cost of drawing the page cannot be measured.");
        var bitmap = new RenderTargetBitmap(RenderPixels, RenderPixels, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
    }
}
