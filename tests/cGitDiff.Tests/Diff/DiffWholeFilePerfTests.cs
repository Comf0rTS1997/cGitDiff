using System.Text;
using System.Windows;
using System.Windows.Controls;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Perf;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Diff;

/// <summary>Opening a big file with its unchanged regions shown must stay cheap: one pass over the lines to lay the rows out, and only the visible rows built on screen.</summary>
[Collection(WpfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class DiffWholeFilePerfTests
{
    private const int FileLines = 200_000;
    private const int ChangeEvery = 2_000;
    private const int Context = 3;
    private const double Viewport = 600;
    private const int RowHeight = 20;
    private const int VisibleSlack = 5;
    private static readonly TimeSpan BuildLimit = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan LayoutLimit = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan UiBusyLimit = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan UiLongestLimit = TimeSpan.FromMilliseconds(150);
    private const int UiPollMilliseconds = 10;
    private const int UiPollRounds = 1000;
    private const int UiRuns = PerfMeasure.MeasuredRuns;
    private const double ViewWidth = 900;
    private const double ViewHeight = 500;
    private static readonly System.Windows.Input.ICommand NoCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(() =>
    {
    });

    private readonly WpfAppFixture wpf;
    private readonly ITestOutputHelper output;

    public DiffWholeFilePerfTests(WpfAppFixture wpf, ITestOutputHelper output)
    {
        this.wpf = wpf;
        this.output = output;
    }

    private static string[] NewSide()
    {
        return Enumerable.Range(1, FileLines).Select(i => $"    var value{i} = Compute(first{i}); // unchanged").ToArray();
    }

    // A hunk of three lines of context each side around every two-thousandth line, the way git prints a big file with scattered edits.
    private static DiffFile ScatteredHunks()
    {
        var text = new StringBuilder();
        text.Append("diff --git a/big.txt b/big.txt\nindex 1111111..2222222 100644\n--- a/big.txt\n+++ b/big.txt\n");

        for (int change = ChangeEvery; change <= FileLines - Context; change += ChangeEvery)
        {
            int first = change - Context;
            int count = (2 * Context) + 1;
            text.Append($"@@ -{first},{count} +{first},{count} @@\n");

            for (int line = first; line < change; line++)
            {
                text.Append($" line {line}\n");
            }

            text.Append($"-old {change}\n+new {change}\n");

            for (int line = change + 1; line <= change + Context; line++)
            {
                text.Append($" line {line}\n");
            }
        }

        return DiffGitParser.Parse(Encoding.UTF8.GetBytes(text.ToString())).Single();
    }

    private static DiffDocumentModel Build(DiffFile file, string[] lines, DiffViewMode mode)
    {
        var actions = new DiffRowActions(false, false, false, NoCommand, NoCommand, NoCommand, NoCommand);
        return DiffDocumentBuilder.Build(new DiffDocumentInputs(file, mode, DiffExpansion.WholeFile, lines, lines.Length, true, actions));
    }

    [Fact]
    public void The_synthetic_file_holds_the_stated_shape_and_whole_file_mode_keeps_its_hunks()
    {
        DiffFile file = ScatteredHunks();
        DiffDocumentModel model = Build(file, NewSide(), DiffViewMode.Inline);

        Assert.Equal((FileLines / ChangeEvery) - 1, file.Hunks.Length);
        Assert.Equal(file.Hunks.Length, model.Primary.Rows.Count(row => row.Kind == DiffRowKind.HunkHeader));
        Assert.DoesNotContain(model.Primary.Rows, row => row.Kind == DiffRowKind.Gap);
        Assert.True(model.Primary.Rows.Length >= FileLines);
    }

    [Fact]
    public void P5_laying_out_the_rows_of_a_two_hundred_thousand_line_file_with_nothing_collapsed_stays_under_the_limit()
    {
        DiffFile file = ScatteredHunks();
        string[] lines = NewSide();

        PerfResult inline = PerfMeasure.Measure("P5 whole file rows inline, 200,000 lines", () => Build(file, lines, DiffViewMode.Inline));
        PerfResult split = PerfMeasure.Measure("P5 whole file rows split, 200,000 lines", () => Build(file, lines, DiffViewMode.Split));

        PerfMeasure.AssertWithin(inline, BuildLimit, output);
        PerfMeasure.AssertWithin(split, BuildLimit, output);
    }

    [Fact]
    public async Task P5_laying_out_a_pane_of_a_two_hundred_thousand_line_file_with_nothing_collapsed_builds_only_what_is_visible_and_stays_under_the_limit()
    {
        DiffPaneModel model = Build(ScatteredHunks(), NewSide(), DiffViewMode.Inline).Primary;
        int visible = 0;

        PerfResult result = await wpf.RunTaskAsync(() => PerfMeasure.MeasureAsync("P5 whole file pane layout, 200,000 lines", async () =>
        {
            DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(model, Viewport);
            visible = pane.TextArea.TextView.VisualLines.Count;
        }));

        PerfMeasure.AssertWithin(result, LayoutLimit, output);
        Assert.InRange(visible, 1, (int)(Viewport / RowHeight) + VisibleSlack);
    }

    // Opens the file through a real view and returns what the UI thread did from the load until the whole file shows.
    private async Task<PerfUiThreadReport> OpenWholeOnceAsync()
    {
        DiffViewModelHarness harness = null!;
        Border root = null!;
        DiffTextHost host = null!;

        await wpf.RunAsync(() =>
        {
            DiffPaneLayoutKit.WearAvalonTemplate();
            harness = new DiffViewModelHarness();
            harness.Diffs.Response = ScatteredHunks();
            harness.Contents.Sides[DiffSide.New] = Encoding.UTF8.GetBytes(string.Concat(NewSide().Select(line => line + '\n')));
            harness.ViewModel.Mode = DiffViewMode.Inline;
            root = new Border { Child = new DiffView { DataContext = harness.ViewModel }, Width = ViewWidth, Height = ViewHeight };
            root.Measure(new Size(ViewWidth, ViewHeight));
            root.Arrange(new Rect(0, 0, ViewWidth, ViewHeight));
            root.UpdateLayout();
            host = (DiffTextHost)((DiffView)root.Child).FindName("TextHost");
        });

        try
        {
            using var meter = PerfUiThreadMeter.Start(wpf.Dispatcher);
            await wpf.RunTaskAsync(async () =>
            {
                await harness.ViewModel.LoadAsync(harness.Unstaged, CancellationToken.None);
                return 0;
            });

            for (int round = 0; round < UiPollRounds && !await wpf.RunAsync(() => IsWholeAndLaidOut(harness.ViewModel, host, root)); round++)
            {
                await Task.Delay(UiPollMilliseconds);
            }

            Assert.True(await wpf.RunAsync(() => IsWholeAndLaidOut(harness.ViewModel, host, root)), "The file was not shown whole in time.");
            return meter.Report();
        }
        finally
        {
            await wpf.RunAsync(() =>
            {
                harness.Dispose();
                DiffPaneLayoutKit.Forget();
            });
        }
    }

    private static bool IsWholeAndLaidOut(DiffViewModel viewModel, DiffTextHost host, FrameworkElement root)
    {
        root.UpdateLayout();
        return viewModel.IsWholeFile && viewModel.Document is { } document && document.Primary.Rows.All(row => row.Kind != DiffRowKind.Gap) && host.PrimaryPane is { HasLayout: true };
    }

    [Fact]
    public async Task P5_opening_a_file_at_the_limit_with_nothing_collapsed_never_holds_the_UI_thread_for_long()
    {
        await OpenWholeOnceAsync();
        var runs = new List<PerfUiThreadReport>();

        for (int run = 0; run < UiRuns; run++)
        {
            runs.Add(await OpenWholeOnceAsync());
        }

        PerfUiThreadReport median = runs.OrderBy(report => report.Longest).ElementAt(runs.Count / 2);
        output.WriteLine($"P5 whole file open, 200,000 lines: UI thread busy {median.Busy.TotalMilliseconds:F1} ms (limit {UiBusyLimit.TotalMilliseconds:F0} ms), longest single operation {median.Longest.TotalMilliseconds:F1} ms (limit {UiLongestLimit.TotalMilliseconds:F0} ms), {median.Operations} operations; longest of each run [{string.Join(", ", runs.Select(report => report.Longest.TotalMilliseconds.ToString("F1")))}] ms");
        Assert.True(median.Longest <= UiLongestLimit, $"The UI thread was held {median.Longest.TotalMilliseconds:F1} ms by one operation.");
        Assert.True(median.Busy <= UiBusyLimit, $"The UI thread was busy {median.Busy.TotalMilliseconds:F1} ms.");
    }
}
