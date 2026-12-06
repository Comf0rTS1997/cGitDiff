using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace cGitDiff.Palette;

/// <summary>A text block that draws the characters at the given indices in the accent color and bold.</summary>
public sealed class PaletteHighlightText : TextBlock
{
    private const string HighlightBrushKey = "AccentTextBrush";

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label),
        typeof(string),
        typeof(PaletteHighlightText),
        new PropertyMetadata(string.Empty, OnChanged));

    public static readonly DependencyProperty HighlightsProperty = DependencyProperty.Register(
        nameof(Highlights),
        typeof(IReadOnlyList<int>),
        typeof(PaletteHighlightText),
        new PropertyMetadata(null, OnChanged));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public IReadOnlyList<int>? Highlights
    {
        get => (IReadOnlyList<int>?)GetValue(HighlightsProperty);
        set => SetValue(HighlightsProperty, value);
    }

    private static void OnChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((PaletteHighlightText)sender).Rebuild();
    }

    private void Rebuild()
    {
        Inlines.Clear();
        var marked = new HashSet<int>(Highlights ?? []);
        var start = 0;
        while (start < Label.Length)
        {
            var isMarked = marked.Contains(start);
            var end = start + 1;
            while (end < Label.Length && marked.Contains(end) == isMarked)
            {
                end++;
            }

            Inlines.Add(MakeRun(Label[start..end], isMarked));
            start = end;
        }
    }

    private Run MakeRun(string text, bool isMarked)
    {
        var run = new Run(text);
        if (isMarked)
        {
            run.FontWeight = FontWeights.Bold;
            run.SetResourceReference(TextElement.ForegroundProperty, HighlightBrushKey);
        }

        return run;
    }
}
