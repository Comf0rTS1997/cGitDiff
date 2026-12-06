using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using cGitDiff.Core.Diff;
using cGitDiff.Themes;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Search;

namespace cGitDiff.Diff;

/// <summary>Which numbers and glyph the gutter beside a pane shows.</summary>
public enum DiffGutterKind
{
    Inline,
    OldSide,
    NewSide,
}

/// <summary>One read-only AvalonEdit pane of a diff: tinted rows, a number gutter, word highlights and syntax colours; the brushes follow the theme.</summary>
public sealed class DiffTextPane : TextEditor
{
    public static readonly DependencyProperty AddedLineBrushProperty = BrushProperty(nameof(AddedLineBrush));
    public static readonly DependencyProperty RemovedLineBrushProperty = BrushProperty(nameof(RemovedLineBrush));
    public static readonly DependencyProperty AddedWordBrushProperty = BrushProperty(nameof(AddedWordBrush));
    public static readonly DependencyProperty RemovedWordBrushProperty = BrushProperty(nameof(RemovedWordBrush));
    public static readonly DependencyProperty HunkHeaderBrushProperty = BrushProperty(nameof(HunkHeaderBrush));
    public static readonly DependencyProperty FillerBrushProperty = BrushProperty(nameof(FillerBrush));
    public static readonly DependencyProperty LineSelectionBrushProperty = BrushProperty(nameof(LineSelectionBrush));
    public static readonly DependencyProperty AddedMarkBrushProperty = BrushProperty(nameof(AddedMarkBrush));
    public static readonly DependencyProperty RemovedMarkBrushProperty = BrushProperty(nameof(RemovedMarkBrush));
    public static readonly DependencyProperty NumberBrushProperty = BrushProperty(nameof(NumberBrush));
    public static readonly DependencyProperty HunkRowHeightProperty = RowHeightDependency(nameof(HunkRowHeight));
    public static readonly DependencyProperty GapRowHeightProperty = RowHeightDependency(nameof(GapRowHeight));
    public static readonly DependencyProperty NumberFontSizeProperty = GutterDependency(nameof(NumberFontSize), typeof(double), 0.0);
    public static readonly DependencyProperty NumberMinWidthProperty = GutterDependency(nameof(NumberMinWidth), typeof(double), 0.0);
    public static readonly DependencyProperty NumberPaddingProperty = GutterDependency(nameof(NumberPadding), typeof(Thickness), default(Thickness));
    public static readonly DependencyProperty MarkWidthProperty = GutterDependency(nameof(MarkWidth), typeof(double), 0.0);
    public static readonly DependencyProperty WordMarkRadiusProperty = DependencyProperty.Register(nameof(WordMarkRadius), typeof(CornerRadius), typeof(DiffTextPane), new PropertyMetadata(default(CornerRadius), OnTextMetricChanged));

    private const string AddedLineKey = "AddLineBrush";
    private const string RemovedLineKey = "DelLineBrush";
    private const string AddedWordKey = "AddWordBrush";
    private const string RemovedWordKey = "DelWordBrush";
    private const string HunkHeaderKey = "HunkBgBrush";
    private const string FillerKey = "FillerBrush";
    private const string LineSelectionKey = "LineselBrush";
    private const string AddedMarkKey = "AddMarkBrush";
    private const string RemovedMarkKey = "DelMarkBrush";
    private const string NumberKey = "T3Brush";
    private const string ForegroundKey = "T1Brush";
    private const string HunkRowHeightKey = "DiffHunkRowHeight";
    private const string GapRowHeightKey = "DiffGapRowHeight";
    private const string NumberFontSizeKey = "DiffGutterNumberFontSize";
    private const string NumberMinWidthKey = "DiffGutterNumberMinWidth";
    private const string NumberPaddingKey = "DiffGutterNumberPadding";
    private const string MarkWidthKey = "DiffGutterMarkWidth";
    private const string WordMarkRadiusKey = "RadiusIndicator";
    private const string SearchStyleKey = "SearchPanelStyle";
    private const int MinTabWidth = 1;

    private readonly DiffWordColorizer wordColorizer;
    private DiffSyntaxColorizer? syntaxColorizer;
    private DiffPaneModel? model;
    private DiffSelection selection = DiffSelection.Empty;

    public DiffTextPane(DiffGutterKind gutter, DiffWordDiffCache wordCache)
    {
        Gutter = new DiffGutterMargin(this, gutter);
        wordColorizer = new DiffWordColorizer(this);
        IsReadOnly = true;
        ShowLineNumbers = false;
        WordWrap = false;
        BorderThickness = new Thickness(0);
        Background = Brushes.Transparent;
        HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto;
        ConfigureOptions();
        BindThemeResources();
        ThemeCodeRows.Attach(this);
        TextArea.LeftMargins.Insert(0, Gutter);
        Renderer = new DiffLineBackgroundRenderer(this, wordCache);
        TextArea.TextView.BackgroundRenderers.Add(Renderer);
        TextArea.TextView.LineTransformers.Add(wordColorizer);
        TextArea.TextView.ElementGenerators.Add(new ThemeCodeRowGenerator(TallRowHeight));
        TextArea.Caret.CaretBrush = Brushes.Transparent;
        Search = InstallSearch();
    }

    public DiffGutterMargin Gutter { get; }

    /// <summary>The scroll offsets as the text view itself has them; the editor's own scroll viewer can still hold the old value after a document change.</summary>
    public double ScrollTop => TextArea.TextView.VerticalOffset;

    public double ScrollLeft => TextArea.TextView.HorizontalOffset;

    public double ScrollExtent => ((IScrollInfo)TextArea.TextView).ExtentHeight;

    public double ScrollViewport => ((IScrollInfo)TextArea.TextView).ViewportHeight;

    /// <summary>The largest vertical offset this pane can show, which is what its own clamp would give.</summary>
    public double MaxScrollTop => Math.Max(0, ScrollExtent - ScrollViewport);

    /// <summary>The largest horizontal offset this pane can show.</summary>
    public double MaxScrollLeft => Math.Max(0, ((IScrollInfo)TextArea.TextView).ExtentWidth - ((IScrollInfo)TextArea.TextView).ViewportWidth);

    /// <summary>True once the pane has been laid out, so its extent and viewport can be trusted.</summary>
    public bool HasLayout => ScrollViewport > 0 && ScrollExtent > 0 && TextArea.TextView.VisualLinesValid;

    internal DiffLineBackgroundRenderer Renderer { get; }

    /// <summary>The find bar of this pane; Ctrl+F opens it while the pane has focus.</summary>
    public SearchPanel Search { get; }

    /// <summary>How often a click asked this pane for keyboard focus; tests read it because an unshown view cannot hold focus.</summary>
    internal int FocusRequests { get; private set; }

    public DiffPaneModel? Model => model;

    public DiffSelection Selection => selection;

    public bool WordDiffEnabled { get; set; } = true;

    public bool IsLineSelectionEnabled { get; set; }

    public Brush AddedLineBrush => (Brush)GetValue(AddedLineBrushProperty);

    public Brush RemovedLineBrush => (Brush)GetValue(RemovedLineBrushProperty);

    public Brush AddedWordBrush => (Brush)GetValue(AddedWordBrushProperty);

    public Brush RemovedWordBrush => (Brush)GetValue(RemovedWordBrushProperty);

    public Brush HunkHeaderBrush => (Brush)GetValue(HunkHeaderBrushProperty);

    public Brush FillerBrush => (Brush)GetValue(FillerBrushProperty);

    public Brush LineSelectionBrush => (Brush)GetValue(LineSelectionBrushProperty);

    public Brush AddedMarkBrush => (Brush)GetValue(AddedMarkBrushProperty);

    public Brush RemovedMarkBrush => (Brush)GetValue(RemovedMarkBrushProperty);

    public Brush NumberBrush => (Brush)GetValue(NumberBrushProperty);

    /// <summary>The height of a hunk header row, which is taller than a code row.</summary>
    public double HunkRowHeight => (double)GetValue(HunkRowHeightProperty);

    /// <summary>The height of the row that stands for collapsed unchanged lines.</summary>
    public double GapRowHeight => (double)GetValue(GapRowHeightProperty);

    /// <summary>The size of the line numbers, which are smaller than the code.</summary>
    public double NumberFontSize => (double)GetValue(NumberFontSizeProperty);

    /// <summary>The least width of one line-number column.</summary>
    public double NumberMinWidth => (double)GetValue(NumberMinWidthProperty);

    /// <summary>The space left and right of a line number inside its column.</summary>
    public Thickness NumberPadding => (Thickness)GetValue(NumberPaddingProperty);

    /// <summary>The width of the column that holds the + or - mark.</summary>
    public double MarkWidth => (double)GetValue(MarkWidthProperty);

    /// <summary>The corner radius of the mark behind a changed word.</summary>
    public CornerRadius WordMarkRadius => (CornerRadius)GetValue(WordMarkRadiusProperty);

    /// <summary>The hunk the caret line belongs to, or DiffViewModel.NoHunk on a collapsed region, revealed context or no line.</summary>
    public int CaretHunkIndex
    {
        get
        {
            int line = TextArea.Caret.Line;

            if (model is null || line < 1 || line > model.Rows.Length || !model.Rows[line - 1].IsInHunk)
            {
                return DiffViewModel.NoHunk;
            }

            return model.Rows[line - 1].HunkIndex;
        }
    }

    /// <summary>Raised when the user clicks a change row in the gutter; the flag says the shift key was held.</summary>
    public event EventHandler<DiffRowClick>? RowClicked;

    public void SetModel(DiffPaneModel newModel)
    {
        model = newModel;
        Document = newModel.TakeDocument();
        Gutter.InvalidateMeasure();
        TextArea.TextView.Redraw();
    }

    /// <summary>Moves keyboard focus into the pane, so the diff keys act on it.</summary>
    public void TakeFocus()
    {
        FocusRequests++;
        TextArea.Focus();
    }

    /// <summary>Opens the find bar and puts the caret in its box.</summary>
    public void OpenSearch()
    {
        Search.Open();
        TextArea.Focus();
        Dispatcher.BeginInvoke(Search.Reactivate, System.Windows.Threading.DispatcherPriority.Input);
    }

    public void ClearModel()
    {
        model = null;
        Document = new TextDocument();
    }

    // Straight to the text view so the change and its event happen now, which a queued scroll viewer command would not do, then the viewer is told so its bars follow.
    public void ScrollTopTo(double offset)
    {
        var scroll = (IScrollInfo)TextArea.TextView;
        scroll.SetVerticalOffset(offset);
        scroll.ScrollOwner?.InvalidateScrollInfo();
    }

    public void ScrollLeftTo(double offset)
    {
        var scroll = (IScrollInfo)TextArea.TextView;
        scroll.SetHorizontalOffset(offset);
        scroll.ScrollOwner?.InvalidateScrollInfo();
    }

    public void SetSelection(DiffSelection newSelection)
    {
        selection = newSelection;
        Gutter.InvalidateVisual();
        TextArea.TextView.InvalidateLayer(KnownLayer.Background);
    }

    public void SetSyntax(string path, bool enabled)
    {
        if (syntaxColorizer is not null)
        {
            TextArea.TextView.LineTransformers.Remove(syntaxColorizer);
            syntaxColorizer = null;
        }

        IHighlightingDefinition? definition = enabled ? HighlightingManager.Instance.GetDefinitionByExtension(System.IO.Path.GetExtension(path)) : null;

        if (definition is null)
        {
            return;
        }

        syntaxColorizer = new DiffSyntaxColorizer(definition);
        TextArea.TextView.LineTransformers.Insert(0, syntaxColorizer);
    }

    public void ApplyEditing(int tabWidth, bool showWhitespace)
    {
        Options.IndentationSize = Math.Max(MinTabWidth, tabWidth);
        Options.ShowSpaces = showWhitespace;
        Options.ShowTabs = showWhitespace;
        Gutter.InvalidateMeasure();
    }

    internal void RaiseRowClicked(DiffRowClick click)
    {
        RowClicked?.Invoke(this, click);
    }

    internal void RedrawAll()
    {
        Gutter.InvalidateVisual();
        TextArea.TextView.Redraw();
    }

    private SearchPanel InstallSearch()
    {
        SearchPanel panel = SearchPanel.Install(this);
        panel.SetResourceReference(StyleProperty, SearchStyleKey);
        return panel;
    }

    private void ConfigureOptions()
    {
        Options.HighlightCurrentLine = false;
        Options.EnableHyperlinks = false;
        Options.EnableEmailHyperlinks = false;
        Options.EnableTextDragDrop = false;
        Options.AllowScrollBelowDocument = false;
        Options.CutCopyWholeLine = false;
    }

    private void BindThemeResources()
    {
        SetResourceReference(AddedLineBrushProperty, AddedLineKey);
        SetResourceReference(RemovedLineBrushProperty, RemovedLineKey);
        SetResourceReference(AddedWordBrushProperty, AddedWordKey);
        SetResourceReference(RemovedWordBrushProperty, RemovedWordKey);
        SetResourceReference(HunkHeaderBrushProperty, HunkHeaderKey);
        SetResourceReference(FillerBrushProperty, FillerKey);
        SetResourceReference(LineSelectionBrushProperty, LineSelectionKey);
        SetResourceReference(AddedMarkBrushProperty, AddedMarkKey);
        SetResourceReference(RemovedMarkBrushProperty, RemovedMarkKey);
        SetResourceReference(NumberBrushProperty, NumberKey);
        SetResourceReference(ForegroundProperty, ForegroundKey);
        SetResourceReference(HunkRowHeightProperty, HunkRowHeightKey);
        SetResourceReference(GapRowHeightProperty, GapRowHeightKey);
        SetResourceReference(NumberFontSizeProperty, NumberFontSizeKey);
        SetResourceReference(NumberMinWidthProperty, NumberMinWidthKey);
        SetResourceReference(NumberPaddingProperty, NumberPaddingKey);
        SetResourceReference(MarkWidthProperty, MarkWidthKey);
        SetResourceReference(WordMarkRadiusProperty, WordMarkRadiusKey);
    }

    private static DependencyProperty GutterDependency(string name, Type type, object defaultValue)
    {
        return DependencyProperty.Register(name, type, typeof(DiffTextPane), new PropertyMetadata(defaultValue, OnGutterMetricChanged));
    }

    private static void OnGutterMetricChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var pane = (DiffTextPane)sender;
        pane.Gutter.InvalidateMeasure();
        pane.Gutter.InvalidateVisual();
    }

    private static DependencyProperty RowHeightDependency(string name)
    {
        return DependencyProperty.Register(name, typeof(double), typeof(DiffTextPane), new PropertyMetadata(0.0, OnTextMetricChanged));
    }

    private static void OnTextMetricChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((DiffTextPane)sender).TextArea.TextView.Redraw();
    }

    private double TallRowHeight(int line)
    {
        if (model is null || line < 1 || line > model.Rows.Length)
        {
            return 0;
        }

        return model.Rows[line - 1].Kind switch
        {
            DiffRowKind.HunkHeader => HunkRowHeight,
            DiffRowKind.Gap => GapRowHeight,
            _ => 0,
        };
    }

    private static DependencyProperty BrushProperty(string name)
    {
        return DependencyProperty.Register(name, typeof(Brush), typeof(DiffTextPane), new PropertyMetadata(Brushes.Transparent, OnBrushChanged));
    }

    private static void OnBrushChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((DiffTextPane)sender).RedrawAll();
    }
}

/// <summary>A click on the gutter of a change row.</summary>
public readonly record struct DiffRowClick(DiffRow Row, bool Extend);
