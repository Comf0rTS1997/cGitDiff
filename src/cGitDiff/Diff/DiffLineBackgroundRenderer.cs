using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using cGitDiff.Core.Diff;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Diff;

/// <summary>Paints the tint of each visible row of a pane: added and removed lines, hunk headers, collapsed regions and hatched fillers, then the changed words with rounded corners; the gutter paints the same row tints beside it.</summary>
public sealed class DiffLineBackgroundRenderer : IBackgroundRenderer
{
    private readonly DiffTextPane pane;
    private readonly DiffWordDiffCache wordCache;

    public DiffLineBackgroundRenderer(DiffTextPane pane, DiffWordDiffCache wordCache)
    {
        this.pane = pane;
        this.wordCache = wordCache;
    }

    /// <summary>How many row tints the last draw painted; tests read it to see that rendering ran.</summary>
    internal int DrawnTints { get; private set; }

    public KnownLayer Layer => KnownLayer.Background;

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        DiffPaneModel? model = pane.Model;

        if (model is null || !textView.VisualLinesValid)
        {
            return;
        }

        DrawnTints = 0;
        DrawTints(textView, drawingContext, model);

        foreach (VisualLine visual in textView.VisualLines)
        {
            int index = visual.FirstDocumentLine.LineNumber - 1;

            if (index < model.Rows.Length)
            {
                DrawWordMarks(textView, drawingContext, visual.FirstDocumentLine, model, index);
            }
        }
    }

    // Drawn in document space under the scroll offsets, so the stripes and the tint of a line move with the text instead of staying put in the view.
    private void DrawTints(TextView textView, DrawingContext drawingContext, DiffPaneModel model)
    {
        double width = Math.Max(((IScrollInfo)textView).ExtentWidth, textView.HorizontalOffset + textView.ActualWidth);
        drawingContext.PushTransform(new TranslateTransform(-textView.HorizontalOffset, -textView.VerticalOffset));

        foreach (VisualLine visual in textView.VisualLines)
        {
            int index = visual.FirstDocumentLine.LineNumber - 1;
            Brush? brush = index < model.Rows.Length ? BrushFor(model.Rows[index]) : null;

            if (brush is not null)
            {
                drawingContext.DrawRectangle(brush, null, new Rect(0, visual.VisualTop, width, visual.Height));
                DrawnTints++;
            }
        }

        drawingContext.Pop();
    }

    internal Brush? BrushFor(DiffRow row)
    {
        return row.Kind switch
        {
            DiffRowKind.HunkHeader => pane.HunkHeaderBrush,
            DiffRowKind.Gap => DiffHatchBrushes.ForGap(pane.FillerBrush),
            DiffRowKind.Filler => DiffHatchBrushes.For(pane.FillerBrush),
            DiffRowKind.Code when row.Change == DiffRowChange.Added => pane.AddedLineBrush,
            DiffRowKind.Code when row.Change == DiffRowChange.Removed => pane.RemovedLineBrush,
            _ => null,
        };
    }

    // The word diff runs only for the lines that get drawn.
    private void DrawWordMarks(TextView textView, DrawingContext drawingContext, DocumentLine line, DiffPaneModel model, int index)
    {
        DiffRow row = model.Rows[index];

        if (!pane.WordDiffEnabled || !row.IsChange || row.PairRow == DiffRow.None || line.Length == 0)
        {
            return;
        }

        bool isRemoved = row.Change == DiffRowChange.Removed;
        string mine = model.Texts[index];
        string other = model.PairPane.Texts[row.PairRow];
        DiffWordResult result = isRemoved ? wordCache.Get(mine, other) : wordCache.Get(other, mine);

        if (result.IsWholeLine)
        {
            return;
        }

        var builder = new BackgroundGeometryBuilder { AlignToWholePixels = true, CornerRadius = pane.WordMarkRadius.TopLeft };

        foreach (DiffWordSpan span in isRemoved ? result.OldSpans : result.NewSpans)
        {
            int start = line.Offset + span.Start;
            int end = Math.Min(line.EndOffset, start + span.Length);

            if (start < end)
            {
                builder.AddSegment(textView, new TextSegment { StartOffset = start, EndOffset = end });
            }
        }

        Geometry? marks = builder.CreateGeometry();

        if (marks is not null)
        {
            drawingContext.DrawGeometry(isRemoved ? pane.RemovedWordBrush : pane.AddedWordBrush, null, marks);
        }
    }
}
