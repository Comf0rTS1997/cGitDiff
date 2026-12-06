using cGitDiff.Diff;
using cGitDiff.Tests.App;
using ICSharpCode.AvalonEdit.Rendering;
using Xunit.Abstractions;

namespace cGitDiff.Tests.Diff;

/// <summary>The code row mechanism must not make a large diff slower: only visible lines are built, and the tall hunk and collapsed rows cost nothing off screen.</summary>
[Collection(WpfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class DiffCodeRowPerfTests
{
    private const int Rows = 20_000;
    private const int HunkEvery = 100;
    private const double Viewport = 600;
    private const int ScrollSteps = 50;
    private const int VisibleSlack = 5;
    private static readonly TimeSpan LayoutLimit = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan ScrollLimit = TimeSpan.FromMilliseconds(750);

    private readonly WpfAppFixture wpf;
    private readonly ITestOutputHelper output;

    public DiffCodeRowPerfTests(WpfAppFixture wpf, ITestOutputHelper output)
    {
        this.wpf = wpf;
        this.output = output;
    }

    // A hunk header and a collapsed row before every hundred code rows, the way a diff with many small hunks looks.
    private static DiffPaneModel BuildModel()
    {
        var rows = new List<DiffRow>(Rows + (2 * Rows / HunkEvery));

        for (int i = 1; i <= Rows; i++)
        {
            if (i % HunkEvery == 1)
            {
                rows.Add(DiffRow.Special(DiffRowKind.Gap, i / HunkEvery));
                rows.Add(DiffRow.Special(DiffRowKind.HunkHeader, i / HunkEvery));
            }

            rows.Add(DiffPaneLayoutKit.Code(i));
        }

        return DiffPaneLayoutKit.ModelOf(rows.ToArray());
    }

    [Fact]
    public async Task P5_laying_out_a_twenty_thousand_row_pane_with_tall_rows_builds_only_what_is_visible_and_stays_under_the_limit()
    {
        DiffPaneModel model = BuildModel();
        int visible = 0;

        PerfResult result = await wpf.RunTaskAsync(() => PerfMeasure.MeasureAsync("P5 pane layout, 20,000 rows with tall rows", async () =>
        {
            DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(model, Viewport);
            visible = pane.TextArea.TextView.VisualLines.Count;
        }));

        PerfResult plain = await wpf.RunTaskAsync(() => PerfMeasure.MeasureAsync("P5 pane layout, same rows on AvalonEdit's natural rows (reference only)", async () =>
        {
            DiffTextPane pane = await DiffPaneLayoutKit.LayOutPlainAsync(model, Viewport);
            Assert.True(pane.TextArea.TextView.VisualLines.Count > 0);
        }));

        output.WriteLine($"{plain.Name}: median {plain.Median.TotalMilliseconds:F1} ms");
        PerfMeasure.AssertWithin(result, LayoutLimit, output);
        Assert.InRange(visible, 1, (int)(Viewport / 20) + VisibleSlack);
    }

    [Fact]
    public async Task P5_scrolling_through_a_twenty_thousand_row_pane_keeps_each_step_under_the_limit()
    {
        DiffPaneModel model = BuildModel();

        PerfResult result = await wpf.RunTaskAsync(async () => await MeasureScrollAsync("P5 scroll, 50 steps across 20,000 rows", await DiffPaneLayoutKit.LayOutAsync(model, Viewport)));
        PerfResult plain = await wpf.RunTaskAsync(async () => await MeasureScrollAsync("P5 scroll on AvalonEdit's natural rows (reference only)", await DiffPaneLayoutKit.LayOutPlainAsync(model, Viewport)));

        output.WriteLine($"{plain.Name}: median {plain.Median.TotalMilliseconds:F1} ms");
        PerfMeasure.AssertWithin(result, ScrollLimit, output);
    }

    // Each step moves the offset and lays out at once, so the time is that of building the newly visible lines.
    private static Task<PerfResult> MeasureScrollAsync(string name, DiffTextPane pane)
    {
        TextView view = pane.TextArea.TextView;
        double step = (view.DocumentHeight - Viewport) / ScrollSteps;

        return PerfMeasure.MeasureAsync(name, () =>
        {
            for (int i = 0; i < ScrollSteps; i++)
            {
                pane.ScrollTopTo(step * i);
                DiffPaneLayoutKit.HostOf(pane).UpdateLayout();
            }

            return Task.CompletedTask;
        });
    }
}
