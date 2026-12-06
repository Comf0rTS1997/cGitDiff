using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace cGitDiff.RichText;

/// <summary>Draws a bar text on a TextBlock: bold runs semibold, code-font runs in the app's code font.</summary>
public static class RichTextInlines
{
    private const string CodeFontKey = "CodeFontFamily";

    public static readonly DependencyProperty SourceProperty = DependencyProperty.RegisterAttached(
        "Source",
        typeof(RichTextLine),
        typeof(RichTextInlines),
        new PropertyMetadata(null, OnSourceChanged));

    public static RichTextLine? GetSource(DependencyObject element)
    {
        return (RichTextLine?)element.GetValue(SourceProperty);
    }

    public static void SetSource(DependencyObject element, RichTextLine? value)
    {
        element.SetValue(SourceProperty, value);
    }

    private static void OnSourceChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBlock block)
        {
            return;
        }

        block.Inlines.Clear();

        foreach (RichTextRun run in ((RichTextLine?)e.NewValue)?.Runs ?? [])
        {
            var inline = new Run(run.Text) { FontWeight = run.IsBold ? FontWeights.SemiBold : FontWeights.Normal };

            if (run.IsMono)
            {
                inline.SetResourceReference(TextElement.FontFamilyProperty, CodeFontKey);
            }

            block.Inlines.Add(inline);
        }
    }
}
