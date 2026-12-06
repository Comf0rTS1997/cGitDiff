using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Diff;
using cGitDiff.Tests.App;
using cGitDiff.Themes;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the ui-b rows UI-B-31 to UI-B-34 and the shared code row mechanism: every line is a fixed row tall and AvalonEdit still draws only what is visible.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffCodeRowTests : IDisposable
{
    private const double CodeRow = 20;
    private const double HunkRow = 30;
    private const double GapRow = 26;
    private const double Viewport = 400;
    private const int LongDocumentRows = 5000;
    private const int VisibleSlack = 3;
    private const string FamilyKey = "CodeFontFamily";
    private const string SizeKey = "FontSizeCode";
    private const double Tolerance = 0.01;

    private readonly WpfAppFixture wpf;

    public DiffCodeRowTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static double[] Heights(DiffTextPane pane)
    {
        return pane.TextArea.TextView.VisualLines.Select(line => line.Height).ToArray();
    }

    private static void AssertHeights(double[] expected, DiffTextPane pane)
    {
        double[] actual = Heights(pane);
        Assert.Equal(expected.Length, actual.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], Tolerance);
        }
    }

    [Fact]
    public Task Code_rows_hunk_headers_and_collapsed_regions_are_20_30_and_26_tall() => wpf.RunAsync(async () =>
    {
        DiffPaneModel model = DiffPaneLayoutKit.ModelOf(
            DiffRow.Special(DiffRowKind.Gap, 0),
            DiffRow.Special(DiffRowKind.HunkHeader, 0),
            DiffPaneLayoutKit.Code(1),
            DiffPaneLayoutKit.Code(2),
            DiffPaneLayoutKit.Code(3));

        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(model, Viewport);

        AssertHeights([GapRow, HunkRow, CodeRow, CodeRow, CodeRow], pane);
        Assert.Equal(CodeRow, pane.TextArea.TextView.DefaultLineHeight, Tolerance);
    });

    [Fact]
    public Task A_long_document_stays_virtualised_and_its_height_is_known_exactly_from_the_start() => wpf.RunAsync(async () =>
    {
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(DiffPaneLayoutKit.CodeModel(LongDocumentRows), Viewport);

        Assert.InRange(pane.TextArea.TextView.VisualLines.Count, 1, (int)(Viewport / CodeRow) + VisibleSlack);
        Assert.Equal(LongDocumentRows * CodeRow, pane.ScrollExtent, Tolerance);
    });

    [Fact]
    public Task The_rows_stay_20_tall_when_the_saved_code_font_and_size_change_while_the_pane_is_open() => wpf.RunAsync(async () =>
    {
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(DiffPaneLayoutKit.CodeModel(10), Viewport);
        DiffPaneLayoutKit.HostOf(pane).Resources[FamilyKey] = new FontFamily("Consolas");
        DiffPaneLayoutKit.HostOf(pane).Resources[SizeKey] = 17.0;
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        await DiffPaneLayoutKit.LayOutAsync(pane, Viewport);

        Assert.Equal(17.0, pane.FontSize);
        Assert.All(Heights(pane), height => Assert.Equal(CodeRow, height, Tolerance));
    });

    [Fact]
    public Task A_font_taller_than_the_row_keeps_its_own_line_height_so_lines_never_overlap() => wpf.RunAsync(async () =>
    {
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(DiffPaneLayoutKit.CodeModel(3), Viewport);
        DiffPaneLayoutKit.HostOf(pane).Resources[SizeKey] = 40.0;
        await DiffPaneLayoutKit.LayOutAsync(pane, Viewport);

        Assert.All(Heights(pane), height => Assert.True(height > CodeRow));
    });

    [Fact]
    public void The_row_font_has_the_row_as_its_line_spacing_and_puts_the_glyphs_in_the_middle()
    {
        var source = new FontFamily("Cascadia Mono");
        const double Size = 12.5;

        FontFamily wrapped = ThemeCodeRowFont.Create(source, Size, CodeRow);

        Assert.Equal(CodeRow, wrapped.LineSpacing * Size, Tolerance);
        double natural = source.LineSpacing * Size;
        double expectedBaseline = Math.Round(((CodeRow - natural) / 2) + (source.Baseline * Size));
        Assert.Equal(expectedBaseline, wrapped.Baseline * Size, Tolerance);
    }

    [Fact]
    public Task Hunk_and_collapsed_rows_use_the_heights_of_the_resources_not_a_literal() => wpf.RunAsync(async () =>
    {
        DiffPaneModel model = DiffPaneLayoutKit.ModelOf(DiffRow.Special(DiffRowKind.HunkHeader, 0), DiffRow.Special(DiffRowKind.Gap, 0));
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(model, Viewport);

        Assert.Equal((double)Application.Current.Resources["DiffHunkRowHeight"], pane.HunkRowHeight);
        Assert.Equal((double)Application.Current.Resources["DiffGapRowHeight"], pane.GapRowHeight);
        AssertHeights([pane.HunkRowHeight, pane.GapRowHeight], pane);
    });
}
