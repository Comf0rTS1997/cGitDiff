using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;

namespace cGitDiff.Themes;

/// <summary>Gives a code editor the app's code font and size on rows of the code row height, following the resources live; Diff, Blame and Conflict panes all call Attach.</summary>
public static class ThemeCodeRows
{
    // The names ThemeCodeFont writes the saved font to, and the row height of Layout.xaml.
    private const string FamilyKey = "CodeFontFamily";
    private const string SizeKey = "FontSizeCode";
    private const string RowHeightKey = "CodeRowHeight";

    private static readonly DependencyProperty SourceFamilyProperty = DependencyProperty.RegisterAttached("SourceFamily", typeof(FontFamily), typeof(ThemeCodeRows), new PropertyMetadata(null, OnInputChanged));
    private static readonly DependencyProperty SourceSizeProperty = DependencyProperty.RegisterAttached("SourceSize", typeof(double), typeof(ThemeCodeRows), new PropertyMetadata(0.0, OnInputChanged));
    private static readonly DependencyProperty RowHeightProperty = DependencyProperty.RegisterAttached("RowHeight", typeof(double), typeof(ThemeCodeRows), new PropertyMetadata(0.0, OnInputChanged));

    /// <summary>Binds the editor's font to the code font resources and puts it on code rows; call once, after any other font binding of the editor.</summary>
    public static void Attach(TextEditor editor)
    {
        editor.SetResourceReference(SourceFamilyProperty, FamilyKey);
        editor.SetResourceReference(SourceSizeProperty, SizeKey);
        editor.SetResourceReference(RowHeightProperty, RowHeightKey);
    }

    /// <summary>The code font as saved, before it is wrapped to the row height; text drawn beside the code, such as line numbers, measures from this one.</summary>
    public static FontFamily? SourceFamilyOf(TextEditor editor)
    {
        return (FontFamily?)editor.GetValue(SourceFamilyProperty);
    }

    public static double RowHeightOf(TextEditor editor)
    {
        return (double)editor.GetValue(RowHeightProperty);
    }

    private static void OnInputChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var editor = (TextEditor)sender;
        FontFamily? family = SourceFamilyOf(editor);
        double size = (double)editor.GetValue(SourceSizeProperty);
        double rowHeight = RowHeightOf(editor);

        if (family is null || size <= 0 || rowHeight <= 0)
        {
            return;
        }

        editor.FontFamily = ThemeCodeRowFont.Create(family, size, rowHeight);
        editor.FontSize = size;
    }
}
