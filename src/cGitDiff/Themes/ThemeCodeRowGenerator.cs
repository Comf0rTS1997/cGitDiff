using System.Windows.Controls;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Themes;

/// <summary>Makes chosen lines taller than the code row by giving them an empty inline object of that height, so AvalonEdit keeps drawing and measuring only the visible lines.</summary>
public sealed class ThemeCodeRowGenerator : VisualLineElementGenerator
{
    private readonly Func<int, double> heightOfLine;

    /// <summary>Takes a 1-based document line number and returns the wanted height, or a value not above the code row for a normal line.</summary>
    public ThemeCodeRowGenerator(Func<int, double> heightOfLine)
    {
        this.heightOfLine = heightOfLine;
    }

    public override int GetFirstInterestedOffset(int startOffset)
    {
        DocumentLine line = CurrentContext.Document.GetLineByOffset(startOffset);
        bool isTall = startOffset == line.Offset && heightOfLine(line.LineNumber) > CurrentContext.TextView.DefaultLineHeight;
        return isTall ? startOffset : -1;
    }

    public override VisualLineElement ConstructElement(int offset)
    {
        TextView view = CurrentContext.TextView;
        double wanted = heightOfLine(CurrentContext.Document.GetLineByOffset(offset).LineNumber);
        var spacer = new Border { Width = 0, Height = wanted };
        TextBlock.SetBaselineOffset(spacer, view.DefaultBaseline + ((wanted - view.DefaultLineHeight) / 2));
        return new InlineObjectElement(0, spacer);
    }
}
