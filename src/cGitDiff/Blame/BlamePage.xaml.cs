using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.Blame;
using cGitDiff.Diff;
using cGitDiff.Menus;
using cGitDiff.Themes;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Search;

namespace cGitDiff.Blame;

/// <summary>The blame page view: it wires the gutter, the hover card and the text to the view model; everything else binds.</summary>
public partial class BlamePage : UserControl
{
    private const int HoverDelayMilliseconds = 400;
    private const int CloseDelayMilliseconds = 300;
    private const string RowTintKey = "AccentSoftBrush";
    private const string RowSeparatorKey = "DividerBrush";
    private const string SearchStyleKey = "SearchPanelStyle";

    private static readonly DependencyProperty RowTintBrushProperty = RowBrush("RowTintBrush");
    private static readonly DependencyProperty RowSeparatorBrushProperty = RowBrush("RowSeparatorBrush");

    private readonly BlameGutterMargin margin;
    private readonly BlameLineHighlightRenderer highlight = new();
    private readonly SearchPanel search;
    private readonly DispatcherTimer showTimer = new() { Interval = TimeSpan.FromMilliseconds(HoverDelayMilliseconds) };
    private readonly DispatcherTimer closeTimer = new() { Interval = TimeSpan.FromMilliseconds(CloseDelayMilliseconds) };
    private BlamePageViewModel? model;
    private HighlightingColorizer? syntax;
    private int pendingLine;
    private Rect pendingBounds;
    private bool hasTakenFocus;

    public BlamePage()
    {
        InitializeComponent();
        ThemeCodeRows.Attach(Editor);
        margin = new BlameGutterMargin(Editor, highlight);
        SetResourceReference(RowTintBrushProperty, RowTintKey);
        SetResourceReference(RowSeparatorBrushProperty, RowSeparatorKey);
        search = SearchPanel.Install(Editor);
        search.SetResourceReference(StyleProperty, SearchStyleKey);
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Find, OnFindExecuted));
        Editor.TextArea.LeftMargins.Insert(0, margin);
        Editor.TextArea.TextView.BackgroundRenderers.Add(highlight);
        Editor.TextArea.TextView.ScrollOffsetChanged += OnScrollOffsetChanged;
        margin.HoverChanged += OnMarginHover;
        margin.LineClicked += OnMarginClicked;
        showTimer.Tick += OnShowTimerTick;
        closeTimer.Tick += OnCloseTimerTick;
        DataContextChanged += OnDataContextChanged;
        Unloaded += OnUnloaded;
    }

    internal BlameGutterMargin Gutter => margin;

    internal BlameLineHighlightRenderer Highlighter => highlight;

    internal SearchPanel Search => search;

    private static DependencyProperty RowBrush(string name)
    {
        return DependencyProperty.Register(name, typeof(Brush), typeof(BlamePage), new PropertyMetadata(null, OnRowBrushChanged));
    }

    private static void OnRowBrushChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var page = (BlamePage)sender;
        page.highlight.HighlightBrush = (Brush?)page.GetValue(RowTintBrushProperty);
        page.highlight.SeparatorBrush = (Brush?)page.GetValue(RowSeparatorBrushProperty);
        page.InvalidateRows();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);

        if (e.Key == Key.Escape && model?.Card is not null)
        {
            model.HideCard();
            e.Handled = true;
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Detach();
        model = e.NewValue as BlamePageViewModel;

        if (model is null)
        {
            return;
        }

        model.PropertyChanged += OnModelPropertyChanged;
        model.AnnotationsChanged += OnAnnotationsChanged;
        model.ScrollToLineRequested += OnScrollToLineRequested;
        model.FindRequested += OnFindRequested;
        ShowLines();
        ShowText();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        showTimer.Stop();
        closeTimer.Stop();
        CardPopup.IsOpen = false;
    }

    private void Detach()
    {
        showTimer.Stop();
        closeTimer.Stop();

        if (model is null)
        {
            return;
        }

        model.PropertyChanged -= OnModelPropertyChanged;
        model.AnnotationsChanged -= OnAnnotationsChanged;
        model.ScrollToLineRequested -= OnScrollToLineRequested;
        model.FindRequested -= OnFindRequested;
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(BlamePageViewModel.Lines):
                ShowLines();
                break;
            case nameof(BlamePageViewModel.Text):
            case nameof(BlamePageViewModel.UseSyntax):
                ShowText();
                break;
            case nameof(BlamePageViewModel.Card):
                ShowCard();
                break;
            case nameof(BlamePageViewModel.IsPickingRevision) when model?.IsPickingRevision == true:
                OpenRevisionPicker();
                break;
        }
    }

    private void ShowLines()
    {
        margin.Bind(model?.Lines, model?.Now ?? DateTimeOffset.UtcNow);
        highlight.Map = model?.Lines;
        highlight.HighlightedCommit = null;
        InvalidateRows();
    }

    private void ShowText()
    {
        if (model is null)
        {
            return;
        }

        Editor.Document = new TextDocument(model.Text);
        ApplySyntax();
        TakeFocusOnce();
    }

    // The text takes the keyboard when it first appears, so Ctrl+F and the arrow keys work at once; a reload after a switch must not pull focus off the switch.
    private void TakeFocusOnce()
    {
        if (hasTakenFocus || model is { Text.Length: 0 })
        {
            return;
        }

        hasTakenFocus = true;
        Editor.TextArea.Focus();
    }

    private void OnFindExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        OpenSearch();
        e.Handled = true;
    }

    private void OnFindRequested(object? sender, EventArgs e)
    {
        OpenSearch();
    }

    // The editor's own Find handler opens the panel, seeds it with a one-line selection and moves focus to its box.
    private void OpenSearch()
    {
        ApplicationCommands.Find.Execute(null, Editor.TextArea);
    }

    private void ApplySyntax()
    {
        if (syntax is not null)
        {
            Editor.TextArea.TextView.LineTransformers.Remove(syntax);
            syntax = null;
        }

        IHighlightingDefinition? definition = model is { UseSyntax: true }
            ? HighlightingManager.Instance.GetDefinitionByExtension(System.IO.Path.GetExtension(model.Path))
            : null;

        if (definition is not null)
        {
            syntax = new DiffSyntaxColorizer(definition);
            Editor.TextArea.TextView.LineTransformers.Insert(0, syntax);
        }
    }

    private void OnAnnotationsChanged(object? sender, EventArgs e)
    {
        margin.InvalidateVisual();
    }

    private void OnScrollToLineRequested(object? sender, int line)
    {
        // The text is replaced right before this event, so the scroll waits until the new document has a layout.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ScrollToLine(line));
    }

    private void ScrollToLine(int line)
    {
        if (line < 1 || line > Editor.Document.LineCount)
        {
            return;
        }

        DocumentLine target = Editor.Document.GetLineByNumber(line);
        Editor.ScrollToLine(line);
        Editor.Select(target.Offset, target.Length);
    }

    private void OnMarginHover(object? sender, BlameMarginHoverEventArgs e)
    {
        if (e.Line == 0)
        {
            showTimer.Stop();
            closeTimer.Start();
            return;
        }

        closeTimer.Stop();
        Highlight(e.Line);
        ScheduleCard(e.Line, e.Bounds);
    }

    private void OnMarginClicked(object? sender, BlameMarginHoverEventArgs e)
    {
        Highlight(e.Line);
        pendingLine = e.Line;
        pendingBounds = e.Bounds;
        OnShowTimerTick(sender, EventArgs.Empty);
    }

    private void Highlight(int line)
    {
        highlight.HighlightedCommit = model?.Lines.CommitAt(line)?.Id;
        InvalidateRows();
    }

    private void ScheduleCard(int line, Rect bounds)
    {
        pendingLine = line;
        pendingBounds = bounds;
        showTimer.Stop();

        if (!ReferenceEquals(model?.Card?.Chunk, model?.Lines.ChunkAt(line)))
        {
            showTimer.Start();
        }
    }

    private async void OnShowTimerTick(object? sender, EventArgs e)
    {
        showTimer.Stop();

        if (model is not null)
        {
            await model.ShowCardAsync(pendingLine, CancellationToken.None);
        }
    }

    private void OnCloseTimerTick(object? sender, EventArgs e)
    {
        closeTimer.Stop();

        if (CardRoot.IsMouseOver)
        {
            return;
        }

        model?.HideCard();
        ClearHighlight();
    }

    private void ShowCard()
    {
        if (model?.Card is null)
        {
            CardPopup.IsOpen = false;
            ClearHighlight();
            return;
        }

        CardPopup.PlacementTarget = margin;
        CardPopup.PlacementRectangle = pendingBounds;
        CardPopup.IsOpen = true;
    }

    private void InvalidateRows()
    {
        Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Background);
        margin.InvalidateVisual();
    }

    private void ClearHighlight()
    {
        highlight.HighlightedCommit = null;
        InvalidateRows();
    }

    private void OnCardMouseEnter(object sender, MouseEventArgs e)
    {
        closeTimer.Stop();
    }

    private void OnCardMouseLeave(object sender, MouseEventArgs e)
    {
        closeTimer.Start();
    }

    private void OnScrollOffsetChanged(object? sender, EventArgs e)
    {
        if (model?.Card is not null)
        {
            model.HideCard();
        }
    }

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        if (model is null)
        {
            return;
        }

        ContextMenu menu = MenuBuilder.BuildContextMenu(model.BuildMoreMenu());
        menu.PlacementTarget = MoreButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void OnPathDropDownClosed(object? sender, EventArgs e)
    {
        model?.ApplyPathCommand.Execute(null);
    }

    private void OnPathKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            model?.ApplyPathCommand.Execute(null);
            e.Handled = true;
        }
    }

    // The picker replaces the pill, so it takes the keyboard with its list open, as a click on the pill asks for.
    private void OpenRevisionPicker()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (model is { IsPickingRevision: true })
            {
                RevisionBox.Focus();
                RevisionBox.IsDropDownOpen = true;
            }
        });
    }

    private void OnRevisionBoxFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false && !RevisionBox.IsDropDownOpen)
        {
            model?.CancelPickRevisionCommand.Execute(null);
        }
    }

    private void OnRevisionDropDownClosed(object? sender, EventArgs e)
    {
        model?.ApplyRevisionCommand.Execute(null);
    }

    private void OnRevisionKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            model?.ApplyRevisionCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !RevisionBox.IsDropDownOpen)
        {
            model?.CancelPickRevisionCommand.Execute(null);
            e.Handled = true;
        }
    }
}
