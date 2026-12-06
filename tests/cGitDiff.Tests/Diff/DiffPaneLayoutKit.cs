using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.Diff;
using cGitDiff.Diff;
using ICSharpCode.AvalonEdit;

namespace cGitDiff.Tests.Diff;

/// <summary>Builds a real pane with AvalonEdit's own template and lays it out, which the test application does not do on its own.</summary>
internal static class DiffPaneLayoutKit
{
    private const string AvalonThemeUri = "pack://application:,,,/ICSharpCode.AvalonEdit;component/Themes/generic.xaml";
    private const double Width = 800;

    private static Style? avalonStyle;

    public static DiffRow Code(int number)
    {
        return new DiffRow(DiffRowKind.Code, DiffRowChange.None, 0, number - 1, number, number, DiffRow.None);
    }

    public static DiffPaneModel ModelOf(params DiffRow[] rows)
    {
        return new DiffPaneModel(rows.Select(row => row.Kind == DiffRowKind.Code ? $"line {row.NewLineNumber}" : string.Empty).ToArray(), rows);
    }

    /// <summary>Pairs of a removed and an added line that differ in one word, the way a block of edited lines looks inline.</summary>
    public static DiffPaneModel ModifiedPairs(int pairs)
    {
        var rows = new DiffRow[pairs * 2];
        var texts = new string[pairs * 2];

        for (int i = 0; i < pairs; i++)
        {
            rows[2 * i] = new DiffRow(DiffRowKind.Code, DiffRowChange.Removed, 0, 2 * i, i + 1, 0, (2 * i) + 1);
            rows[(2 * i) + 1] = new DiffRow(DiffRowKind.Code, DiffRowChange.Added, 0, (2 * i) + 1, 0, i + 1, 2 * i);
            texts[2 * i] = $"let value{i} = old{i};";
            texts[(2 * i) + 1] = $"let value{i} = new{i};";
        }

        return new DiffPaneModel(texts, rows);
    }

    public static DiffPaneModel CodeModel(int count)
    {
        return ModelOf(Enumerable.Range(1, count).Select(Code).ToArray());
    }

    public static Task<DiffTextPane> LayOutAsync(DiffPaneModel model, double height)
    {
        return LayOutAsync(model, height, DiffGutterKind.Inline);
    }

    public static Task<DiffTextPane> LayOutAsync(DiffPaneModel model, double height, DiffGutterKind gutter)
    {
        return LayOutAsync(model, height, gutter, new DiffWordDiffCache());
    }

    public static async Task<DiffTextPane> LayOutAsync(DiffPaneModel model, double height, DiffGutterKind gutter, DiffWordDiffCache wordCache)
    {
        var pane = new DiffTextPane(gutter, wordCache) { Style = AvalonStyle() };
        var host = new Border { Child = pane };
        pane.SetModel(model);
        await LayOutAsync(pane, height);
        return pane;
    }

    /// <summary>The same pane without the code row mechanism: the saved font as it is and no tall rows, for comparing what the mechanism costs.</summary>
    public static async Task<DiffTextPane> LayOutPlainAsync(DiffPaneModel model, double height)
    {
        var pane = new DiffTextPane(DiffGutterKind.Inline, new DiffWordDiffCache()) { Style = AvalonStyle() };
        var host = new Border { Child = pane };
        pane.FontFamily = new FontFamily("Cascadia Mono");
        pane.TextArea.TextView.ElementGenerators.Remove(pane.TextArea.TextView.ElementGenerators.OfType<ICSharpCode.AvalonEdit.Rendering.VisualLineElementGenerator>().Last());
        pane.SetModel(model);
        await LayOutAsync(pane, height);
        return pane;
    }

    /// <summary>The border a laid out pane sits in; resources set on it reach the pane the way those of a window would.</summary>
    public static Border HostOf(TextEditor pane)
    {
        return (Border)pane.Parent;
    }

    public static async Task LayOutAsync(TextEditor pane, double height)
    {
        Border host = HostOf(pane);
        host.Measure(new Size(Width, height));
        host.Arrange(new Rect(0, 0, Width, height));
        host.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        host.UpdateLayout();
    }

    /// <summary>Makes every pane a diff view builds on its own wear AvalonEdit's template, so a whole view lays out; call Forget when the test ends.</summary>
    public static void WearAvalonTemplate()
    {
        Application.Current.Resources[typeof(DiffTextPane)] = new Style(typeof(DiffTextPane), AvalonStyle());
    }

    public static void Forget()
    {
        Application.Current.Resources.Remove(typeof(DiffTextPane));
    }

    private static Style AvalonStyle()
    {
        if (avalonStyle is null)
        {
            var dictionary = new ResourceDictionary { Source = new Uri(AvalonThemeUri, UriKind.Absolute) };
            avalonStyle = (Style)dictionary[typeof(TextEditor)];
        }

        return avalonStyle;
    }
}
