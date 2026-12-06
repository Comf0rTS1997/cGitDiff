using System.Windows;
using cGitDiff.Diff;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Support;

namespace cGitDiff.Tests.Diff;

/// <summary>Regression tests for the row bands: the line tints and the stripes of fillers and collapsed rows must move with the text on both axes, not stay put in the view.</summary>
[Collection(WpfCollection.Name)]
public sealed class DiffBandScrollTests : IDisposable
{
    private const double Viewport = 100;
    private const double TallViewport = 300;
    private const int LongLine = 200;
    private const int AddedRows = 12;
    private const int FillerRows = 4;
    private const int SamplesAcross = 60;
    private const double HalfRow = 10;
    private const double PixelCentre = 0.5;
    private const double VerticalShift = 3;
    private const double HorizontalShift = 7;
    private const double Tolerance = 0.5;
    private const double InkOverhang = 1;

    private readonly WpfAppFixture wpf;

    public DiffBandScrollTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private static DiffRow Added(int number)
    {
        return new DiffRow(DiffRowKind.Code, DiffRowChange.Added, 0, number - 1, 0, number, DiffRow.None);
    }

    private static DiffPaneModel LongAddedLines()
    {
        DiffRow[] rows = Enumerable.Range(1, AddedRows).Select(Added).ToArray();
        return new DiffPaneModel(rows.Select(_ => new string('x', LongLine)).ToArray(), rows);
    }

    // A code row, then the filler rows to be sampled, then more code, so the stripes sit well inside the view.
    private static DiffPaneModel WithFillerAndGap()
    {
        var rows = new List<DiffRow> { DiffPaneLayoutKit.Code(1) };
        rows.AddRange(Enumerable.Repeat(DiffRow.Special(DiffRowKind.Filler, 0), FillerRows));
        rows.Add(DiffRow.Special(DiffRowKind.Gap, 0));
        rows.AddRange(Enumerable.Range(2, AddedRows).Select(DiffPaneLayoutKit.Code));
        var texts = rows.Select(row => row.Kind == DiffRowKind.Code ? new string('x', LongLine) : string.Empty).ToArray();
        return new DiffPaneModel(texts, rows.ToArray());
    }

    private static int Mismatches(Func<double, double, double> before, Func<double, double, double> after, double fromX, double y, double dx, double dy)
    {
        return Enumerable.Range(0, SamplesAcross).Count(step =>
        {
            double x = fromX + step + PixelCentre;
            return (before(x, y) > 0) != (after(x - dx, y - dy) > 0);
        });
    }

    [Fact]
    public Task A_line_tint_covers_its_whole_line_and_moves_with_it_on_both_axes() => wpf.RunAsync(async () =>
    {
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(LongAddedLines(), Viewport);
        pane.ScrollTopTo(VerticalShift * 10);
        pane.ScrollLeftTo(HorizontalShift * 10);
        await DiffPaneLayoutKit.LayOutAsync(pane, Viewport);

        DrawingRecording recording = DrawingRecording.Of(pane.TextArea.TextView);
        List<RecordedShape> tints = recording.PaintedWith(pane.AddedLineBrush).ToList();
        List<RecordedShape> texts = recording.Shapes.Where(shape => shape.IsText && shape.Bounds.Bottom > 0 && shape.Bounds.Top < Viewport).ToList();

        Assert.NotEmpty(texts);
        Assert.True(pane.ScrollLeft > 0 && pane.ScrollTop > 0, "The pane did not scroll, so the test shows nothing.");
        Assert.All(texts, text => Assert.Contains(tints, tint => Rect.Inflate(tint.Bounds, InkOverhang, InkOverhang).Contains(text.Bounds)));
    });

    [Fact]
    public Task The_stripes_of_a_filler_row_move_with_the_rows_when_the_view_scrolls_down() => wpf.RunAsync(async () =>
    {
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(WithFillerAndGap(), TallViewport);
        double inFiller = pane.TextArea.TextView.DefaultLineHeight + HalfRow;
        DrawingRecording before = DrawingRecording.Of(pane.TextArea.TextView);

        pane.ScrollTopTo(VerticalShift);
        await DiffPaneLayoutKit.LayOutAsync(pane, TallViewport);
        DrawingRecording after = DrawingRecording.Of(pane.TextArea.TextView);

        Assert.Equal(VerticalShift, pane.ScrollTop, Tolerance);
        Assert.InRange(Covered(before, inFiller), SamplesAcross / 4, 3 * SamplesAcross / 4);
        Assert.Equal(0, Mismatches((x, y) => before.CoverageAt(new Point(x, y)), (x, y) => after.CoverageAt(new Point(x, y)), 0, inFiller, 0, VerticalShift));
    });

    [Fact]
    public Task The_lines_of_a_collapsed_row_move_with_the_text_when_the_view_scrolls_sideways() => wpf.RunAsync(async () =>
    {
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(WithFillerAndGap(), TallViewport);
        double inGap = pane.TextArea.TextView.DefaultLineHeight * (1 + FillerRows) + (pane.GapRowHeight / 2);
        DrawingRecording before = DrawingRecording.Of(pane.TextArea.TextView);

        pane.ScrollLeftTo(HorizontalShift);
        await DiffPaneLayoutKit.LayOutAsync(pane, TallViewport);
        DrawingRecording after = DrawingRecording.Of(pane.TextArea.TextView);

        Assert.Equal(HorizontalShift, pane.ScrollLeft, Tolerance);
        Assert.True(Covered(before, inGap) > 0, "Nothing is drawn in the collapsed row, so the test shows nothing.");
        Assert.Equal(0, Mismatches((x, y) => before.CoverageAt(new Point(x, y)), (x, y) => after.CoverageAt(new Point(x, y)), HorizontalShift, inGap, HorizontalShift, 0));
    });

    [Fact]
    public Task The_stripes_of_a_filler_row_in_the_gutter_move_with_the_rows_when_the_view_scrolls_down() => wpf.RunAsync(async () =>
    {
        DiffTextPane pane = await DiffPaneLayoutKit.LayOutAsync(WithFillerAndGap(), TallViewport);
        double inFiller = pane.TextArea.TextView.DefaultLineHeight + HalfRow;
        DrawingRecording before = DrawingRecording.Of(pane.Gutter);

        pane.ScrollTopTo(VerticalShift);
        await DiffPaneLayoutKit.LayOutAsync(pane, TallViewport);
        DrawingRecording after = DrawingRecording.Of(pane.Gutter);

        Assert.InRange(Covered(before, inFiller), SamplesAcross / 4, 3 * SamplesAcross / 4);
        Assert.Equal(0, Mismatches((x, y) => before.CoverageAt(new Point(x, y)), (x, y) => after.CoverageAt(new Point(x, y)), 0, inFiller, 0, VerticalShift));
    });

    private static int Covered(DrawingRecording recording, double y)
    {
        return Enumerable.Range(0, SamplesAcross).Count(x => recording.CoverageAt(new Point(x + PixelCentre, y)) > 0);
    }
}
