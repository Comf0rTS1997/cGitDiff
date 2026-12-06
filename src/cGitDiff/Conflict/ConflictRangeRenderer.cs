using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.Conflict;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Conflict;

/// <summary>Paints the lines of each conflict chunk of a pane across the text area, in the tint of that pane and chunk.</summary>
public sealed class ConflictRangeRenderer : IBackgroundRenderer
{
    private readonly ConflictTextPane pane;

    public ConflictRangeRenderer(ConflictTextPane pane)
    {
        this.pane = pane;
    }

    /// <summary>How many line tints the last draw painted; tests read it to see that rendering ran.</summary>
    internal int DrawnLines { get; private set; }

    public KnownLayer Layer => KnownLayer.Background;

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        DrawnLines = 0;

        if (pane.Ranges.Count == 0 || !textView.VisualLinesValid)
        {
            return;
        }

        foreach (var visual in textView.VisualLines)
        {
            var chunk = pane.ChunkOfLine(visual.FirstDocumentLine.LineNumber - 1);

            if (chunk >= 0 && pane.TintOf(chunk) is { } brush)
            {
                // The chunk bar sits in the top of the first line, so its tint starts below the bar.
                var top = visual.VisualTop - textView.VerticalOffset + pane.BarSpaceOf(visual);
                drawingContext.DrawRectangle(brush, null, new Rect(0, top, textView.ActualWidth, visual.Height - pane.BarSpaceOf(visual)));
                DrawnLines++;
            }
        }
    }
}
