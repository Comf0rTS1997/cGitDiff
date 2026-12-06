using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using cGitDiff.Core.Diff;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Diff;

/// <summary>Shows the panes of a diff: one editor inline, two with synced scrolling when split, plus the overview ruler and the row-action overlay.</summary>
public sealed class DiffTextHost : Grid
{
    private const string DividerKey = "DividerBrush";
    private const string RulerWidthKey = "DiffRulerWidth";
    private const double DefaultRulerWidth = 12;
    private const double WheelLinesPerNotch = 3;
    private const double WheelNotch = 120;
    private const int ContextRowsAboveChange = 2;
    private const double OffsetTolerance = 0.5;

    private readonly DiffWordDiffCache wordCache = new();
    private readonly DiffOverviewRuler ruler = new();
    private readonly Border divider = new() { BorderThickness = new Thickness(1, 0, 0, 0) };
    private readonly DiffHorizontalWheel horizontalWheel;
    private DiffViewModel? viewModel;
    private DiffTextPane? primary;
    private DiffTextPane? secondary;
    private DiffRowActionLayer? layer;
    private DiffDocumentModel? shown;
    private DiffFile? shownFile;
    private DiffLocation? shownLocation;
    private bool? builtSplit;
    private bool isSyncing;
    private bool isAwaitingLayout;
    private int? pendingRow;
    private double? pendingOffset;
    private double? pendingBasis;
    private int changeCursor = -1;
    private double sharedTop;
    private double sharedLeft;

    public DiffTextHost()
    {
        divider.SetResourceReference(Border.BorderBrushProperty, DividerKey);
        ruler.SetResourceReference(WidthProperty, RulerWidthKey);
        ruler.RowRequested += OnRulerRowRequested;
        horizontalWheel = new DiffHorizontalWheel(this, Panes);
    }

    public DiffViewModel? ViewModel => viewModel;

    internal DiffHorizontalWheel HorizontalWheel => horizontalWheel;

    public DiffTextPane? PrimaryPane => primary;

    public DiffTextPane? SecondaryPane => secondary;

    public DiffRowActionLayer? ActionLayer => layer;

    public void Bind(DiffViewModel? newModel)
    {
        if (viewModel is not null)
        {
            viewModel.PropertyChanged -= OnViewModelChanged;
            viewModel.NavigationRequested -= OnNavigationRequested;
            viewModel.FindRequested -= OnFindRequested;
        }

        viewModel = newModel;

        if (viewModel is not null)
        {
            viewModel.PropertyChanged += OnViewModelChanged;
            viewModel.NavigationRequested += OnNavigationRequested;
            viewModel.FindRequested += OnFindRequested;
        }

        Show(viewModel?.Document);
    }

    /// <summary>Lets go of the view model so a view that left the screen does not keep it, or is kept by it.</summary>
    public void Unbind()
    {
        if (viewModel is null)
        {
            return;
        }

        viewModel.PropertyChanged -= OnViewModelChanged;
        viewModel.NavigationRequested -= OnNavigationRequested;
        viewModel.FindRequested -= OnFindRequested;
        CancelScroll();
        ForgetPlace();
    }

    /// <summary>Scrolls so the row sits a little below the top, the way a jump to a change should look; it waits for the first layout when the panes are not measured yet.</summary>
    public void ScrollToRow(int row)
    {
        if (primary is null || shown is null)
        {
            return;
        }

        if (!primary.HasLayout)
        {
            RequestScroll(row, null);
            return;
        }

        ApplyOffset(primary, TopOfRow(primary, row));
    }

    private double TopOfRow(DiffTextPane pane, int row)
    {
        int line = Math.Clamp(row - ContextRowsAboveChange, 0, Math.Max(0, shown!.RowCount - 1)) + 1;
        return pane.TextArea.TextView.GetVisualTopByDocumentLine(line);
    }

    // The panes follow the clamped value, so an offset past the end never reaches them and cannot bounce between the two.
    private void ApplyOffset(DiffTextPane pane, double wanted)
    {
        double target = Math.Clamp(wanted, 0, pane.MaxScrollTop);

        if (Math.Abs(target - pane.ScrollTop) > OffsetTolerance)
        {
            pane.ScrollTopTo(target);
        }
    }

    // One scroll per request: it runs on the next layout pass that measured the panes, then lets go of the event.
    private void RequestScroll(int? row, double? offset)
    {
        pendingRow = row;
        pendingOffset = offset;
        pendingBasis = null;

        if (!isAwaitingLayout)
        {
            isAwaitingLayout = true;
            LayoutUpdated += OnLayoutUpdated;
        }
    }

    private void CancelScroll()
    {
        pendingRow = null;
        pendingOffset = null;
        pendingBasis = null;

        if (isAwaitingLayout)
        {
            isAwaitingLayout = false;
            LayoutUpdated -= OnLayoutUpdated;
        }
    }

    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (primary is null || !primary.HasLayout)
        {
            return;
        }

        int? row = pendingRow;
        double? offset = pendingOffset;
        double? basis = pendingBasis;
        CancelScroll();

        if (basis is { } placed && Math.Abs(primary.ScrollTop - placed) > OffsetTolerance)
        {
            return;
        }

        if (row is { } wantedRow)
        {
            ApplyOffset(primary, TopOfRow(primary, wantedRow));
        }
        else if (offset is { } wantedOffset)
        {
            ApplyOffset(primary, wantedOffset);
        }
    }

    // The same path of the same diff after a refresh is the same file, even though the reload made a new FileDiff, so the view keeps its place.
    private bool IsSameFile(DiffViewModel? current)
    {
        DiffFile? now = current?.Source;
        return shownFile is not null && now is not null && shownFile.Path == now.Path && shownFile.OldPath == now.OldPath && Equals(shownLocation, current!.Location);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DiffViewModel.Document):
                Show(viewModel?.Document);
                break;
            case nameof(DiffViewModel.Selection):
                ApplySelection();
                break;
            case nameof(DiffViewModel.DisplaySettings):
                ApplyDisplaySettings();
                break;
            case nameof(DiffViewModel.CanStageSource):
                ApplySelectionEnabled();
                break;
        }
    }

    private void Show(DiffDocumentModel? document)
    {
        if (document is null)
        {
            Clear();
            return;
        }

        bool sameFile = IsSameFile(viewModel);
        double previousOffset = primary?.ScrollTop ?? 0;
        int? placeAfter = sameFile ? RowAtSamePlace(document) : null;
        DiffDocumentModel? previousDocument = shown;

        if (primary is null || builtSplit != document.IsSplit)
        {
            BuildPanes(document.IsSplit);
        }

        shown = document;
        shownFile = viewModel?.Source;
        shownLocation = viewModel?.Location;
        primary!.SetModel(document.Primary);
        secondary?.SetModel(document.Secondary!);
        layer!.SetModel(document);
        ruler.SetMarks(document.Marks, document.RowCount);
        ApplyDisplaySettings();
        ApplySelection();
        ApplySelectionEnabled();
        ForgetCaretHunk();
        ForgetPlace();
        changeCursor = -1;

        if (sameFile)
        {
            // A request that is still waiting for layout already holds the place to return to, in the rows of the old document; the live offset is the reset one by now.
            if (!isAwaitingLayout)
            {
                RequestPlace(placeAfter, previousOffset);
            }
            else if (previousDocument is not null && pendingRow is { } pending)
            {
                pendingRow = DiffRowAnchor.Find(previousDocument.Primary, pending, document.Primary) ?? pending;
            }

            return;
        }

        CancelScroll();

        if (document.Marks.Count > 0)
        {
            changeCursor = 0;
            RequestScroll(document.Marks[0].Row, null);
        }
    }

    // Rows can come or go above the view, as when the unchanged regions open or close, so the place is kept by what the top row shows instead of by its distance from the top.
    private int? RowAtSamePlace(DiffDocumentModel next)
    {
        if (primary is null || shown is null || primary.Document.LineCount == 0)
        {
            return null;
        }

        int topRow = primary.TextArea.TextView.GetDocumentLineByVisualTop(primary.ScrollTop)?.LineNumber - 1 ?? 0;
        int? row = DiffRowAnchor.Find(shown.Primary, topRow, next.Primary);
        return row == topRow ? null : row;
    }

    // Brings back the place of the view before the swap, unless the view is moved before the next layout pass: the place it was given then is the newer one.
    private void RequestPlace(int? topRow, double offset)
    {
        if (topRow is { } row)
        {
            RequestScroll(row + ContextRowsAboveChange, null);
        }
        else
        {
            RequestScroll(null, offset);
        }

        pendingBasis = primary!.ScrollTop;
    }

    private void Clear()
    {
        CancelScroll();
        shown = null;
        shownFile = null;
        shownLocation = null;
        changeCursor = -1;
        primary?.ClearModel();
        secondary?.ClearModel();
        layer?.SetModel(null);
        ruler.SetMarks([], 0);
        ForgetCaretHunk();
        ForgetPlace();
    }

    private void BuildPanes(bool split)
    {
        DetachPanes();
        builtSplit = split;
        Children.Clear();
        ColumnDefinitions.Clear();
        primary = new DiffTextPane(split ? DiffGutterKind.OldSide : DiffGutterKind.Inline, wordCache);
        primary.VerticalScrollBarVisibility = split ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
        AddColumn(new GridLength(1, GridUnitType.Star));
        Place(primary, 0);

        if (split)
        {
            AddColumn(GridLength.Auto);
            AddColumn(new GridLength(1, GridUnitType.Star));
            secondary = new DiffTextPane(DiffGutterKind.NewSide, wordCache) { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Place(divider, 1);
            Place(secondary, 2);
        }

        AddColumn(GridLength.Auto);
        Place(ruler, ColumnDefinitions.Count - 1);
        layer = new DiffRowActionLayer(primary.TextArea.TextView);
        SetColumnSpan(layer, ColumnDefinitions.Count - 1);
        Children.Add(layer);
        AttachPanes();
    }

    private void AddColumn(GridLength width)
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = width });
    }

    private void Place(UIElement element, int column)
    {
        SetColumn(element, column);
        Children.Add(element);
    }

    private void AttachPanes()
    {
        foreach (DiffTextPane pane in Panes())
        {
            pane.TextArea.TextView.ScrollOffsetChanged += OnScrollChanged;
            pane.TextArea.TextView.VisualLinesChanged += OnVisualLinesChanged;
            pane.TextArea.Caret.PositionChanged += OnCaretMoved;
            pane.RowClicked += OnRowClicked;
        }

        layer!.PreviewMouseWheel += OnOverlayWheel;
    }

    private void DetachPanes()
    {
        foreach (DiffTextPane pane in Panes())
        {
            pane.TextArea.TextView.ScrollOffsetChanged -= OnScrollChanged;
            pane.TextArea.TextView.VisualLinesChanged -= OnVisualLinesChanged;
            pane.TextArea.Caret.PositionChanged -= OnCaretMoved;
            pane.RowClicked -= OnRowClicked;
        }

        if (layer is not null)
        {
            layer.PreviewMouseWheel -= OnOverlayWheel;
        }

        primary = null;
        secondary = null;
    }

    private IEnumerable<DiffTextPane> Panes()
    {
        return new[] { primary, secondary }.OfType<DiffTextPane>();
    }

    private DiffTextPane? PaneOf(object? textView)
    {
        return Panes().FirstOrDefault(pane => ReferenceEquals(pane.TextArea.TextView, textView));
    }

    private void OnScrollChanged(object? sender, EventArgs e)
    {
        if (isSyncing || primary is null)
        {
            return;
        }

        DiffTextPane? origin = PaneOf(sender);

        if (origin is null)
        {
            return;
        }

        if (!origin.HasLayout)
        {
            TakeRawPlaceFrom(origin);
            return;
        }

        isSyncing = true;

        try
        {
            HoldInRange(origin);
            TakePlaceFrom(origin);

            foreach (DiffTextPane pane in Panes().Where(pane => pane.HasLayout))
            {
                ShowSharedPlaceIn(pane);
            }
        }
        finally
        {
            isSyncing = false;
        }
    }

    // A pane that is not laid out yet has no range to cut a scroll to, so the place is taken as it was asked; a pane put back at the old place by the next layout would undo a scroll made in between.
    private void TakeRawPlaceFrom(DiffTextPane pane)
    {
        sharedTop = pane.ScrollTop;
        sharedLeft = pane.ScrollLeft;
    }

    // A pane that shows more or less than its share of the place was moved by the user; one that shows its share, cut back to its own range or put there by us, has nothing new to say.
    private void TakePlaceFrom(DiffTextPane pane)
    {
        if (Math.Abs(pane.ScrollTop - ShareOfTop(pane)) > OffsetTolerance)
        {
            sharedTop = IsAtEnd(pane) ? double.PositiveInfinity : pane.ScrollTop;
        }

        if (Math.Abs(pane.ScrollLeft - ShareOfLeft(pane)) > OffsetTolerance)
        {
            sharedLeft = pane.ScrollLeft;
        }
    }

    private double ShareOfTop(DiffTextPane pane)
    {
        return Math.Min(sharedTop, pane.MaxScrollTop);
    }

    private double ShareOfLeft(DiffTextPane pane)
    {
        return Math.Min(sharedLeft, pane.MaxScrollLeft);
    }

    private void ShowSharedPlaceIn(DiffTextPane pane)
    {
        double top = ShareOfTop(pane);
        double left = ShareOfLeft(pane);

        if (Math.Abs(pane.ScrollTop - top) > OffsetTolerance)
        {
            pane.ScrollTopTo(top);
        }

        if (Math.Abs(pane.ScrollLeft - left) > OffsetTolerance)
        {
            pane.ScrollLeftTo(left);
        }
    }

    private void ForgetPlace()
    {
        sharedTop = 0;
        sharedLeft = 0;
    }

    // A pane with nothing to scroll is not at an end, or any growth of the diff would carry its view away.
    private static bool IsAtEnd(DiffTextPane pane)
    {
        return pane.MaxScrollTop > OffsetTolerance && pane.ScrollTop >= pane.MaxScrollTop - OffsetTolerance;
    }

    // Hunk and collapsed rows count at the code row height until drawn, so ranges grow after a layout; a pane goes back to its share of the place, which keeps a view at the end there.
    private void OnVisualLinesChanged(object? sender, EventArgs e)
    {
        DiffTextPane? pane = PaneOf(sender);

        if (isSyncing || pane is not { HasLayout: true })
        {
            return;
        }

        isSyncing = true;

        try
        {
            ShowSharedPlaceIn(pane);
        }
        finally
        {
            isSyncing = false;
        }
    }

    // The scroll bar and the wheel can ask a pane for more than it can show; it is put back at its end at once, so that value is never taken as the place.
    private static void HoldInRange(DiffTextPane pane)
    {
        if (pane.ScrollTop > pane.MaxScrollTop + OffsetTolerance)
        {
            pane.ScrollTopTo(pane.MaxScrollTop);
        }

        if (pane.ScrollLeft > pane.MaxScrollLeft + OffsetTolerance)
        {
            pane.ScrollLeftTo(pane.MaxScrollLeft);
        }
    }

    private void OnOverlayWheel(object sender, MouseWheelEventArgs e)
    {
        if (primary is null)
        {
            return;
        }

        double lines = SystemParameters.WheelScrollLines > 0 ? SystemParameters.WheelScrollLines : WheelLinesPerNotch;
        double delta = e.Delta / WheelNotch * lines * primary.TextArea.TextView.DefaultLineHeight;
        ApplyOffset(primary, primary.ScrollTop - delta);
        e.Handled = true;
    }

    private void OnRowClicked(object? sender, DiffRowClick click)
    {
        viewModel?.SelectLine(click.Row.HunkIndex, click.Row.LineIndex, click.Extend);
    }

    // The pane whose caret moved last decides, since in split view both panes hold a caret.
    private void OnCaretMoved(object? sender, EventArgs e)
    {
        DiffTextPane? moved = Panes().FirstOrDefault(pane => ReferenceEquals(pane.TextArea.Caret, sender));
        viewModel?.SetCaretHunk(moved?.CaretHunkIndex ?? DiffViewModel.NoHunk);
    }

    // A rebuilt document puts the caret on its first line without the user choosing it, so a hunk command must not act on that.
    private void ForgetCaretHunk()
    {
        viewModel?.SetCaretHunk(DiffViewModel.NoHunk);
    }

    private void OnRulerRowRequested(object? sender, int row)
    {
        ScrollToRow(row);
        SyncCursorTo(row);
    }

    private void SyncCursorTo(int row)
    {
        if (shown is null)
        {
            return;
        }

        for (int i = 0; i < shown.Marks.Count; i++)
        {
            if (shown.Marks[i].Row <= row)
            {
                changeCursor = i;
            }
        }
    }

    // The pane that holds focus is searched, otherwise the first one, so the find bar opens where the user was looking.
    private void OnFindRequested(object? sender, EventArgs e)
    {
        DiffTextPane? target = Panes().FirstOrDefault(pane => pane.TextArea.IsKeyboardFocusWithin) ?? primary;
        target?.OpenSearch();
    }

    private void OnNavigationRequested(object? sender, DiffNavigationDirection direction)
    {
        if (shown is null || shown.Marks.Count == 0)
        {
            return;
        }

        int next = direction == DiffNavigationDirection.Next ? changeCursor + 1 : changeCursor - 1;
        changeCursor = Math.Clamp(next, 0, shown.Marks.Count - 1);
        ScrollToRow(shown.Marks[changeCursor].Row);
    }

    private void ApplySelection()
    {
        foreach (DiffTextPane pane in Panes())
        {
            pane.SetSelection(viewModel?.Selection ?? DiffSelection.Empty);
        }
    }

    private void ApplySelectionEnabled()
    {
        foreach (DiffTextPane pane in Panes())
        {
            pane.IsLineSelectionEnabled = viewModel?.CanStageSource ?? false;
        }
    }

    private void ApplyDisplaySettings()
    {
        DiffSettings display = viewModel?.DisplaySettings ?? new DiffSettings();
        string path = viewModel?.Source?.Path ?? string.Empty;

        foreach (DiffTextPane pane in Panes())
        {
            pane.ApplyEditing(display.TabWidth, display.ShowWhitespace);
            pane.WordDiffEnabled = display.WordDiff;
            pane.SetSyntax(path, display.SyntaxHighlighting && !SystemParameters.HighContrast);
            pane.RedrawAll();
        }
    }
}
