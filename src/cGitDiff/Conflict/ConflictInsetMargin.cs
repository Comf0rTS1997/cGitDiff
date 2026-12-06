using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Conflict;

/// <summary>The 12 px inset left of the code: it carries the chunk tint so the fill runs edge to edge, and the accent bar of the chunk the page is on.</summary>
public sealed class ConflictInsetMargin : AbstractMargin
{
    private const string InsetKey = "SpaceLg";
    private const string BarWidthKey = "ConflictCurrentBarWidth";

    private readonly ConflictTextPane pane;

    public ConflictInsetMargin(ConflictTextPane pane)
    {
        this.pane = pane;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        return new Size(pane.TryFindResource(InsetKey) is double inset ? inset : 0, 0);
    }

    protected override void OnTextViewChanged(TextView oldTextView, TextView newTextView)
    {
        if (oldTextView is not null)
        {
            oldTextView.VisualLinesChanged -= OnVisualLinesChanged;
            oldTextView.ScrollOffsetChanged -= OnVisualLinesChanged;
        }

        base.OnTextViewChanged(oldTextView!, newTextView);

        if (newTextView is not null)
        {
            newTextView.VisualLinesChanged += OnVisualLinesChanged;
            newTextView.ScrollOffsetChanged += OnVisualLinesChanged;
        }

        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var view = TextView;

        if (view is null || !view.VisualLinesValid)
        {
            return;
        }

        var barWidth = pane.TryFindResource(BarWidthKey) is double width ? width : 0;
        var accent = pane.TryFindResource(ConflictTints.CurrentBarKey) as Brush;

        foreach (var visual in view.VisualLines)
        {
            var chunk = pane.ChunkOfLine(visual.FirstDocumentLine.LineNumber - 1);

            if (chunk < 0)
            {
                continue;
            }

            var top = visual.VisualTop - view.VerticalOffset + pane.BarSpaceOf(visual);
            var height = visual.Height - pane.BarSpaceOf(visual);

            if (pane.TintOf(chunk) is { } brush)
            {
                drawingContext.DrawRectangle(brush, null, new Rect(0, top, ActualWidth, height));
            }

            if (chunk == pane.CurrentChunk && accent is not null)
            {
                drawingContext.DrawRectangle(accent, null, new Rect(0, top, barWidth, height));
            }
        }
    }

    private void OnVisualLinesChanged(object? sender, EventArgs e)
    {
        InvalidateVisual();
    }
}
