using System.Windows.Controls;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Conflict;

/// <summary>Holds the chunk bars over the text of a pane and keeps one bar per visible chunk, moved with the scrolling; the other chunks have none.</summary>
public sealed class ConflictChunkBarLayer : Canvas
{
    private readonly ConflictTextPane pane;
    private readonly Dictionary<int, ConflictChunkBar> shown = [];

    public ConflictChunkBarLayer(ConflictTextPane pane)
    {
        this.pane = pane;
        pane.TextArea.TextView.VisualLinesChanged += OnLayoutChanged;
        pane.TextArea.TextView.ScrollOffsetChanged += OnLayoutChanged;
        SizeChanged += OnLayoutChanged;
    }

    /// <summary>How many bars the layer holds now; tests read it.</summary>
    internal int BarCount => shown.Count;

    internal ConflictChunkBar? BarOf(int chunk)
    {
        return shown.GetValueOrDefault(chunk);
    }

    public void Refresh()
    {
        var view = pane.TextArea.TextView;
        var visible = new HashSet<int>();

        if (view.VisualLinesValid && pane.BarHeight > 0)
        {
            foreach (var visual in view.VisualLines)
            {
                var chunk = pane.IsChunkStart(visual.FirstDocumentLine.LineNumber - 1) ? pane.ChunkOfLine(visual.FirstDocumentLine.LineNumber - 1) : -1;

                if (chunk >= 0)
                {
                    Place(chunk, visual.VisualTop - view.VerticalOffset);
                    visible.Add(chunk);
                }
            }
        }

        foreach (var gone in shown.Keys.Where(chunk => !visible.Contains(chunk)).ToList())
        {
            Children.Remove(shown[gone]);
            shown.Remove(gone);
        }
    }

    private void Place(int chunk, double top)
    {
        if (!shown.TryGetValue(chunk, out var bar))
        {
            bar = new ConflictChunkBar(pane.Kind);
            shown[chunk] = bar;
            Children.Add(bar);
        }

        bar.Update(chunk, pane.ChoiceOf(chunk), pane.LineCountOf(chunk), pane.ChunkCommand);
        bar.Width = ActualWidth;
        bar.Height = pane.BarHeight;
        SetLeft(bar, 0);
        SetTop(bar, top);
    }

    private void OnLayoutChanged(object? sender, EventArgs e)
    {
        Refresh();
    }
}
