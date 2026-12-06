using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Conflict;

/// <summary>Draws the lines of an unresolved chunk of the result pane in the warn colour, as the demo does.</summary>
public sealed class ConflictRangeColorizer : DocumentColorizingTransformer
{
    private readonly ConflictTextPane pane;

    public ConflictRangeColorizer(ConflictTextPane pane)
    {
        this.pane = pane;
    }

    protected override void ColorizeLine(DocumentLine line)
    {
        var chunk = pane.ChunkOfLine(line.LineNumber - 1);

        if (chunk < 0 || !pane.IsUnresolved(chunk) || pane.TryFindResource(ConflictTints.UnresolvedTextKey) is not Brush warn)
        {
            return;
        }

        ChangeLinePart(line.Offset, line.EndOffset, element => element.TextRunProperties.SetForegroundBrush(warn));
    }
}
