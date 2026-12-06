using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using cGitDiff.Core.Conflict;
using cGitDiff.Themes;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Search;

namespace cGitDiff.Conflict;

/// <summary>Which of the four panes of the three-way view a ConflictTextPane is.</summary>
public enum ConflictPaneKind
{
    Ours,
    Theirs,
    Base,
    Result,
}

/// <summary>One AvalonEdit pane of the conflict view: tints the chunks, shows an action bar above each, and for the result pane reports edits.</summary>
public sealed class ConflictTextPane : TextEditor
{
    public static readonly DependencyProperty PaneProperty = DependencyProperty.Register(
        nameof(Pane), typeof(ConflictPane), typeof(ConflictTextPane), new PropertyMetadata(null, OnPaneChanged));

    public static readonly DependencyProperty ChoicesProperty = DependencyProperty.Register(
        nameof(Choices), typeof(IReadOnlyList<ConflictResolution>), typeof(ConflictTextPane), new PropertyMetadata(null, OnLookChanged));

    public static readonly DependencyProperty ChunkLinesProperty = DependencyProperty.Register(
        nameof(ChunkLines), typeof(IReadOnlyList<int>), typeof(ConflictTextPane), new PropertyMetadata(null, OnLookChanged));

    public static readonly DependencyProperty ChunkCommandProperty = DependencyProperty.Register(
        nameof(ChunkCommand), typeof(ICommand), typeof(ConflictTextPane), new PropertyMetadata(null, OnLookChanged));

    public static readonly DependencyProperty CurrentChunkProperty = DependencyProperty.Register(
        nameof(CurrentChunk), typeof(int), typeof(ConflictTextPane), new PropertyMetadata(0, OnCurrentChunkChanged));

    public static readonly DependencyProperty RevealRequestProperty = DependencyProperty.Register(
        nameof(RevealRequest), typeof(int), typeof(ConflictTextPane), new PropertyMetadata(0, OnRevealRequested));

    private const string SearchStyleKey = "SearchPanelStyle";
    private const string ForegroundKey = "T1Brush";
    private const string BarHeightKey = "ConflictChunkBarHeight";
    private const string ScrollViewerPart = "PART_ScrollViewer";

    private readonly SearchPanel search;
    private readonly ConflictChunkBarLayer bars;
    private bool isApplyingPane;
    private bool revealPending;
    private int[] chunkStarts = [];

    public ConflictTextPane()
    {
        Document ??= new TextDocument();
        BorderThickness = new Thickness(0);
        Background = Brushes.Transparent;
        ShowLineNumbers = false;
        WordWrap = false;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        Options.EnableHyperlinks = false;
        Options.EnableEmailHyperlinks = false;
        Options.HighlightCurrentLine = false;
        SetResourceReference(ForegroundProperty, ForegroundKey);
        ThemeCodeRows.Attach(this);
        Renderer = new ConflictRangeRenderer(this);
        TextArea.TextView.BackgroundRenderers.Add(Renderer);
        TextArea.TextView.ElementGenerators.Add(new ConflictChunkSpacer(this));
        TextArea.TextView.LineTransformers.Add(new ConflictRangeColorizer(this));
        TextArea.LeftMargins.Insert(0, new ConflictInsetMargin(this));
        bars = new ConflictChunkBarLayer(this);
        TextArea.TextView.InsertLayer(bars, KnownLayer.Text, LayerInsertionPosition.Above);
        Document.TextChanged += OnDocumentChanged;
        search = SearchPanel.Install(TextArea);
        search.SetResourceReference(StyleProperty, SearchStyleKey);
        SizeChanged += (_, _) => RevealIfPending();
    }

    public ConflictPaneKind Kind { get; set; }

    public ConflictPane? Pane
    {
        get => (ConflictPane?)GetValue(PaneProperty);
        set => SetValue(PaneProperty, value);
    }

    /// <summary>The choice per chunk of the result pane, which decides which chunks still show their markers.</summary>
    public IReadOnlyList<ConflictResolution>? Choices
    {
        get => (IReadOnlyList<ConflictResolution>?)GetValue(ChoicesProperty);
        set => SetValue(ChoicesProperty, value);
    }

    /// <summary>How many lines each chunk has on this side, for the bar above it.</summary>
    public IReadOnlyList<int>? ChunkLines
    {
        get => (IReadOnlyList<int>?)GetValue(ChunkLinesProperty);
        set => SetValue(ChunkLinesProperty, value);
    }

    /// <summary>Runs with a ConflictChunkChoice when a button of a chunk bar is pressed.</summary>
    public ICommand? ChunkCommand
    {
        get => (ICommand?)GetValue(ChunkCommandProperty);
        set => SetValue(ChunkCommandProperty, value);
    }

    public int CurrentChunk
    {
        get => (int)GetValue(CurrentChunkProperty);
        set => SetValue(CurrentChunkProperty, value);
    }

    /// <summary>Changes when a file has been loaded, which scrolls the pane to the current chunk.</summary>
    public int RevealRequest
    {
        get => (int)GetValue(RevealRequestProperty);
        set => SetValue(RevealRequestProperty, value);
    }

    /// <summary>Raised when the user, not the view model, changed the text.</summary>
    public event EventHandler? TextEdited;

    /// <summary>The find panel of this pane; Ctrl+F opens it while the pane has the focus.</summary>
    internal SearchPanel Search => search;

    internal ConflictRangeRenderer Renderer { get; }

    internal ConflictChunkBarLayer Bars => bars;

    internal IReadOnlyList<ConflictLineRange> Ranges => Pane?.ChunkRanges ?? [];

    /// <summary>The height of the bar above a chunk; zero in a pane that has none.</summary>
    internal double BarHeight => Kind == ConflictPaneKind.Base ? 0 : TryFindResource(BarHeightKey) is double height ? height : 0;

    internal bool IsChunkStart(int line)
    {
        return BarHeight > 0 && Array.BinarySearch(chunkStarts, line) >= 0;
    }

    internal double BarSpaceOf(VisualLine visual)
    {
        return IsChunkStart(visual.FirstDocumentLine.LineNumber - 1) ? BarHeight : 0;
    }

    /// <summary>The chunk a document line belongs to, or -1 for a line between chunks.</summary>
    internal int ChunkOfLine(int line)
    {
        var index = Array.BinarySearch(chunkStarts, line);
        index = index >= 0 ? index : ~index - 1;
        return index >= 0 && line < Ranges[index].EndLine ? index : -1;
    }

    internal ConflictResolution ChoiceOf(int chunk)
    {
        var choices = Choices;
        return choices is not null && chunk < choices.Count ? choices[chunk] : ConflictResolution.Unresolved;
    }

    internal bool IsUnresolved(int chunk)
    {
        return ConflictTints.IsUnresolved(Kind, ChoiceOf(chunk));
    }

    internal Brush? TintOf(int chunk)
    {
        return ConflictTints.FillFor(this, Kind, ChoiceOf(chunk));
    }

    internal int LineCountOf(int chunk)
    {
        var lines = ChunkLines;
        return lines is not null && chunk < lines.Count ? lines[chunk] : 0;
    }

    /// <summary>Opens the find panel, as Ctrl+F does inside the pane.</summary>
    public void OpenSearch()
    {
        search.Open();
    }

    internal void Repaint()
    {
        TextArea.TextView.InvalidateLayer(KnownLayer.Background);
        bars.Refresh();
    }

    private static void OnPaneChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((ConflictTextPane)sender).ApplyPane((ConflictPane?)e.NewValue);
    }

    private static void OnLookChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((ConflictTextPane)sender).Repaint();
    }

    private static void OnRevealRequested(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var pane = (ConflictTextPane)sender;
        pane.revealPending = true;
        pane.RevealIfPending();
    }

    private static void OnCurrentChunkChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var pane = (ConflictTextPane)sender;
        pane.Repaint();
        pane.ScrollToChunk((int)e.NewValue);
    }

    private void ApplyPane(ConflictPane? pane)
    {
        var text = pane?.Text ?? string.Empty;
        chunkStarts = (pane?.ChunkRanges ?? []).Select(range => range.StartLine).ToArray();

        if (!string.Equals(Document.Text, text, StringComparison.Ordinal))
        {
            isApplyingPane = true;
            try
            {
                Document.Text = text;
            }
            finally
            {
                isApplyingPane = false;
            }
        }

        IsReadOnly = Kind != ConflictPaneKind.Result;
        TextArea.TextView.Redraw();
        Repaint();
    }

    private void RevealIfPending()
    {
        if (!revealPending || GetTemplateChild(ScrollViewerPart) is null || ActualHeight <= 0)
        {
            return;
        }

        revealPending = false;
        ScrollToChunk(CurrentChunk);
    }

    private void ScrollToChunk(int index)
    {
        if (index < 0 || index >= Ranges.Count || Document.LineCount == 0)
        {
            return;
        }

        ScrollToLine(Math.Min(Ranges[index].StartLine + 1, Document.LineCount));
    }

    private void OnDocumentChanged(object? sender, EventArgs e)
    {
        if (!isApplyingPane && Kind == ConflictPaneKind.Result)
        {
            TextEdited?.Invoke(this, EventArgs.Empty);
        }
    }
}
