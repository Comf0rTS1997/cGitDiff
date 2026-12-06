using System.Windows;
using System.Windows.Input;
using cGitDiff.Diff;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Support;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the ui-b rows UI-B-35 to UI-B-37: number cells of the demo width, the selection on the number cells only, and the stripes of fillers and collapsed rows.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffGutterRowTests : IDisposable
{
    private const double Viewport = 300;
    private const int StripeSpan = 60;
    private const double PixelCentre = 0.5;
    private const int StripePeriod = 6;
    private const double HalfTolerance = 0.2;
    private const double Tolerance = 0.01;
    private const double NumberSize = 11.5;
    private const int InsideRow = 2;
    private const int FarLineNumber = 1234567;

    private readonly WpfAppFixture wpf;

    public DiffGutterRowTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static DiffRow Added(int number, int hunk, int line)
    {
        return new DiffRow(DiffRowKind.Code, DiffRowChange.Added, hunk, line, 0, number, DiffRow.None);
    }

    private static double TopOf(DiffTextPane pane, int row)
    {
        TextView view = pane.TextArea.TextView;
        return view.GetVisualTopByDocumentLine(row + 1) - view.VerticalOffset;
    }

    // The columns of one pixel across a row that the stripes cover at the middle of the row.
    private static int CoveredColumns(DrawingRecording recording, double y, int count)
    {
        return Enumerable.Range(0, count).Count(x => recording.CoverageAt(new Point(x + PixelCentre, y)) > 0);
    }

    [Theory]
    [InlineData(DiffGutterKind.Inline, 2)]
    [InlineData(DiffGutterKind.OldSide, 1)]
    [InlineData(DiffGutterKind.NewSide, 1)]
    public Task Number_columns_are_as_wide_as_the_resources_say_with_a_mark_column_after_them(DiffGutterKind kind, int columns) => wpf.RunAsync(async () =>
    {
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(DiffPaneLayoutKit.CodeModel(5), Viewport, kind);

        double expected = (columns * (double)Application.Current.Resources["DiffGutterNumberMinWidth"]) + (double)Application.Current.Resources["DiffGutterMarkWidth"];
        Assert.Equal(expected, pane.Gutter.DesiredSize.Width, Tolerance);
        Assert.Equal(NumberSize, pane.NumberFontSize);
    });

    [Fact]
    public Task A_very_long_line_number_widens_its_column_beyond_the_minimum() => wpf.RunAsync(async () =>
    {
        var far = new DiffRow(DiffRowKind.Code, DiffRowChange.None, 0, 0, FarLineNumber, FarLineNumber, DiffRow.None);
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(DiffPaneLayoutKit.ModelOf(far), Viewport, DiffGutterKind.NewSide);

        Assert.True(pane.Gutter.DesiredSize.Width > pane.NumberMinWidth + pane.MarkWidth);
    });

    [Fact]
    public Task A_selected_line_colours_its_number_cells_and_leaves_the_code_row_as_it_was() => wpf.RunAsync(async () =>
    {
        DiffPaneModel model = DiffPaneLayoutKit.ModelOf(Added(1, 0, 0), Added(2, 0, 1), DiffPaneLayoutKit.Code(3));
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(model, Viewport);
        Assert.Empty(DrawingRecording.Of(pane.Gutter).PaintedWith(pane.LineSelectionBrush));
        List<string> codeBefore = DrawingRecording.Of(pane.TextArea.TextView).Signature.ToList();

        pane.SetSelection(DiffSelection.Empty.Toggle(0, 1));
        await DiffPaneLayoutKit.LayOutAsync(pane, Viewport);
        DrawingRecording gutter = DrawingRecording.Of(pane.Gutter);
        List<string> codeAfter = DrawingRecording.Of(pane.TextArea.TextView).Signature.ToList();

        RecordedShape cells = Assert.Single(gutter.PaintedWith(pane.LineSelectionBrush));
        Assert.True(cells.Contains(new Point(InsideRow, TopOf(pane, 1) + InsideRow)));
        Assert.False(cells.Contains(new Point(InsideRow, TopOf(pane, 0) + InsideRow)));
        Assert.True(cells.Bounds.Right < pane.Gutter.ActualWidth, "The mark column is not part of the selected cells.");
        Assert.Equal(codeBefore, codeAfter);
    });

    [Fact]
    public Task Resting_on_a_change_line_of_the_gutter_marks_it_with_a_hand_and_leaving_clears_it() => wpf.RunAsync(async () =>
    {
        DiffPaneModel model = DiffPaneLayoutKit.ModelOf(DiffPaneLayoutKit.Code(1), Added(2, 0, 1));
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(model, Viewport);
        pane.IsLineSelectionEnabled = true;
        double changeY = TopOf(pane, 1) + InsideRow;
        double contextY = TopOf(pane, 0) + InsideRow;

        Assert.Equal(1, pane.Gutter.SelectableRowAt(changeY));
        Assert.Equal(-1, pane.Gutter.SelectableRowAt(contextY));

        pane.Gutter.SetHover(pane.Gutter.SelectableRowAt(changeY));
        Assert.Equal(1, pane.Gutter.HoverRow);
        Assert.Equal(Cursors.Hand, pane.Gutter.Cursor);

        pane.Gutter.SetHover(-1);
        Assert.Null(pane.Gutter.Cursor);
    });

    [Fact]
    public Task A_filler_row_is_striped_across_the_gutter_with_half_of_each_period_covered() => wpf.RunAsync(async () =>
    {
        DiffPaneModel model = DiffPaneLayoutKit.ModelOf(DiffPaneLayoutKit.Code(1), DiffRow.Special(DiffRowKind.Filler, 0), DiffPaneLayoutKit.Code(2));
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(model, Viewport);

        DrawingRecording gutter = DrawingRecording.Of(pane.Gutter);

        int covered = CoveredColumns(gutter, TopOf(pane, 1) + (pane.TextArea.TextView.DefaultLineHeight / 2), StripeSpan);
        Assert.InRange(covered / (double)StripeSpan, 0.5 - HalfTolerance, 0.5 + HalfTolerance);
    });

    [Fact]
    public Task A_collapsed_row_draws_one_pixel_lines_six_apart_in_the_text() => wpf.RunAsync(async () =>
    {
        DiffPaneModel model = DiffPaneLayoutKit.ModelOf(DiffRow.Special(DiffRowKind.Gap, 0), DiffPaneLayoutKit.Code(1));
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(model, Viewport);

        DrawingRecording text = DrawingRecording.Of(pane.TextArea.TextView);

        Assert.Equal(StripeSpan / StripePeriod, CoveredColumns(text, TopOf(pane, 0) + (pane.GapRowHeight / 2), StripeSpan));
    });
}
