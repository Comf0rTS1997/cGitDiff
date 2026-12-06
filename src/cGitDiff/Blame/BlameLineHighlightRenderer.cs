using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.Blame;
using cGitDiff.Core.Git;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Blame;

/// <summary>Draws the rows of the blame text: the divider above the first line of each block, and the tint on every line of the hovered commit.</summary>
public sealed class BlameLineHighlightRenderer : IBackgroundRenderer
{
    /// <summary>The height of the divider that opens a block, in device-independent pixels.</summary>
    public const double SeparatorThickness = 1;

    public BlameLineMap? Map { get; set; }

    public GitObjectId? HighlightedCommit { get; set; }

    public Brush? HighlightBrush { get; set; }

    public Brush? SeparatorBrush { get; set; }

    public KnownLayer Layer => KnownLayer.Background;

    /// <summary>How many lines the last draw tinted; tests read it to see that rendering ran.</summary>
    internal int DrawnLines { get; private set; }

    public bool IsHighlighted(BlameCommit commit)
    {
        return HighlightBrush is not null && HighlightedCommit is { } highlighted && commit.Id == highlighted;
    }

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        DrawnLines = 0;

        if (Map is null || !textView.VisualLinesValid)
        {
            return;
        }

        foreach (VisualLine visual in textView.VisualLines)
        {
            int line = visual.FirstDocumentLine.LineNumber;

            if (Map.CommitAt(line) is not { } commit)
            {
                continue;
            }

            var area = new Rect(0, visual.VisualTop - textView.VerticalOffset, textView.ActualWidth, visual.Height);

            if (IsHighlighted(commit))
            {
                drawingContext.DrawRectangle(HighlightBrush, null, area);
                DrawnLines++;
            }

            if (SeparatorBrush is not null && Map.IsBlockStart(line))
            {
                drawingContext.DrawRectangle(SeparatorBrush, null, new Rect(area.X, area.Y, area.Width, SeparatorThickness));
            }
        }
    }
}
