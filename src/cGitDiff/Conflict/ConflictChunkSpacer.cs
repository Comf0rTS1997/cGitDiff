using System.Windows.Controls;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Conflict;

/// <summary>Makes the first line of every chunk taller by the height of its action bar, with a zero-width element, so the bar floats over empty space and the text stays where it was.</summary>
public sealed class ConflictChunkSpacer : VisualLineElementGenerator
{
    private readonly ConflictTextPane pane;

    public ConflictChunkSpacer(ConflictTextPane pane)
    {
        this.pane = pane;
    }

    public override int GetFirstInterestedOffset(int startOffset)
    {
        var line = CurrentContext.Document.GetLineByOffset(startOffset);
        return line.Offset >= startOffset && pane.IsChunkStart(line.LineNumber - 1) ? line.Offset : -1;
    }

    public override VisualLineElement ConstructElement(int offset)
    {
        // The element sits on the baseline, so it must be as tall as the bar plus the text above that baseline.
        return new InlineObjectElement(0, new Border { Width = 0, Height = pane.BarHeight + CurrentContext.TextView.DefaultBaseline });
    }
}
