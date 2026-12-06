using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Diff;

/// <summary>Dims the no-newline notes; the changed words are drawn by the background renderer, so their marks can have rounded corners.</summary>
public sealed class DiffWordColorizer : DocumentColorizingTransformer
{
    private readonly DiffTextPane pane;

    public DiffWordColorizer(DiffTextPane pane)
    {
        this.pane = pane;
    }

    protected override void ColorizeLine(DocumentLine line)
    {
        DiffPaneModel? model = pane.Model;
        int index = line.LineNumber - 1;

        if (model is null || index >= model.Rows.Length || line.Length == 0)
        {
            return;
        }

        if (model.Rows[index].Kind == DiffRowKind.Marker)
        {
            ChangeLinePart(line.Offset, line.EndOffset, element => element.TextRunProperties.SetForegroundBrush(pane.NumberBrush));
        }
    }
}
