using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using cGitDiff.Themes;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Diff;

/// <summary>The gutter of a diff pane: old and new line numbers and the + / - mark, the row tints beside the text, and a click that picks a change line for staging.</summary>
public sealed class DiffGutterMargin : AbstractMargin
{
    private const int MinDigits = 3;
    private const int NoRow = -1;
    private const string AddedGlyph = "+";
    private const string RemovedGlyph = "−";
    private const string MeasureDigit = "0";

    private readonly DiffTextPane pane;
    private readonly DiffGutterKind kind;
    private int hoverRow = NoRow;

    public DiffGutterMargin(DiffTextPane pane, DiffGutterKind kind)
    {
        this.pane = pane;
        this.kind = kind;
    }

    /// <summary>How many rows the last render drew numbers for; tests read it to see that rendering ran.</summary>
    internal int DrawnRows { get; private set; }

    /// <summary>The row the pointer rests on while it can be picked; the number cells of that row show the selection colour.</summary>
    internal int HoverRow => hoverRow;

    private int NumberColumns => kind == DiffGutterKind.Inline ? 2 : 1;

    // The numbers use the code font as saved, because the font the editor draws with is wrapped to the row height.
    private FontFamily NumberFamily => ThemeCodeRows.SourceFamilyOf(pane) ?? pane.FontFamily;

    protected override Size MeasureOverride(Size availableSize)
    {
        return new Size((NumberColumns * NumberColumnWidth()) + pane.MarkWidth, 0);
    }

    protected override void OnTextViewChanged(TextView oldTextView, TextView newTextView)
    {
        if (oldTextView is not null)
        {
            oldTextView.VisualLinesChanged -= OnVisualLinesChanged;
            oldTextView.ScrollOffsetChanged -= OnVisualLinesChanged;
        }

        base.OnTextViewChanged(oldTextView!, newTextView);

        if (newTextView is not null)
        {
            newTextView.VisualLinesChanged += OnVisualLinesChanged;
            newTextView.ScrollOffsetChanged += OnVisualLinesChanged;
        }

        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        TextView? view = TextView;
        DiffPaneModel? model = pane.Model;

        if (view is null || model is null || !view.VisualLinesValid)
        {
            return;
        }

        double columnWidth = NumberColumnWidth();
        var documentShift = new TranslateTransform(0, -view.VerticalOffset);
        documentShift.Freeze();
        DrawnRows = 0;

        foreach (VisualLine visual in view.VisualLines)
        {
            int index = visual.FirstDocumentLine.LineNumber - 1;

            if (index >= model.Rows.Length)
            {
                continue;
            }

            DiffRow row = model.Rows[index];
            var area = new Rect(0, visual.VisualTop - view.VerticalOffset, ActualWidth, visual.Height);
            Brush? tint = pane.Renderer.BrushFor(row);

            if (tint is not null)
            {
                DrawTint(drawingContext, tint, visual, documentShift);
            }

            if (row.Kind == DiffRowKind.Code)
            {
                DrawRow(drawingContext, row, index, area, columnWidth, view.DefaultBaseline);
                DrawnRows++;
            }
        }
    }

    // Drawn in document space under the vertical offset, so the stripes of a filler or collapsed row move with the rows.
    private void DrawTint(DrawingContext drawingContext, Brush tint, VisualLine visual, Transform documentShift)
    {
        drawingContext.PushTransform(documentShift);
        drawingContext.DrawRectangle(tint, null, new Rect(0, visual.VisualTop, ActualWidth, visual.Height));
        drawingContext.Pop();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);

        // The keys S and U act on the focused diff, so a click here must move focus into it even when it picks no line.
        pane.TakeFocus();

        if (HandleClick(e.GetPosition(this).Y, (Keyboard.Modifiers & ModifierKeys.Shift) != 0))
        {
            e.Handled = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SetHover(SelectableRowAt(e.GetPosition(this).Y));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(NoRow);
    }

    /// <summary>Picks the change line at a point of the gutter; false when there is no selectable line there.</summary>
    internal bool HandleClick(double y, bool extend)
    {
        int index = SelectableRowAt(y);

        if (index == NoRow)
        {
            return false;
        }

        pane.RaiseRowClicked(new DiffRowClick(pane.Model!.Rows[index], extend));
        return true;
    }

    /// <summary>The row under a point of the gutter when it is a change line that can be picked, otherwise -1.</summary>
    internal int SelectableRowAt(double y)
    {
        TextView? view = TextView;
        DiffPaneModel? model = pane.Model;

        if (view is null || model is null || !pane.IsLineSelectionEnabled)
        {
            return NoRow;
        }

        ICSharpCode.AvalonEdit.Document.DocumentLine? line = view.GetDocumentLineByVisualTop(y + view.VerticalOffset);

        if (line is null || line.LineNumber > model.Rows.Length || !model.Rows[line.LineNumber - 1].IsChange)
        {
            return NoRow;
        }

        return line.LineNumber - 1;
    }

    /// <summary>Marks the row the pointer rests on, or none; the number cells of that row take the selection colour.</summary>
    internal void SetHover(int index)
    {
        if (index == hoverRow)
        {
            return;
        }

        hoverRow = index;
        Cursor = index == NoRow ? null : Cursors.Hand;
        InvalidateVisual();
    }

    private double NumberColumnWidth()
    {
        int digits = Math.Max(MinDigits, (pane.Model?.MaxLineNumber ?? 0).ToString(CultureInfo.InvariantCulture).Length);
        Thickness padding = pane.NumberPadding;
        double text = (digits * Format(MeasureDigit, Brushes.Black, NumberFamily, pane.NumberFontSize).Width) + padding.Left + padding.Right;
        return Math.Max(pane.NumberMinWidth, text);
    }

    private void DrawRow(DrawingContext context, DiffRow row, int index, Rect area, double columnWidth, double codeBaseline)
    {
        bool isSelected = row.IsChange && pane.Selection.Contains(row.HunkIndex, row.LineIndex);
        double numbersWidth = NumberColumns * columnWidth;

        if (isSelected || index == hoverRow)
        {
            context.DrawRectangle(pane.LineSelectionBrush, null, new Rect(area.X, area.Y, numbersWidth, area.Height));
        }

        Brush numberBrush = isSelected ? pane.Foreground : pane.NumberBrush;
        double x = 0;

        if (kind != DiffGutterKind.NewSide)
        {
            DrawNumber(context, row.OldLineNumber, x, area.Y, columnWidth, numberBrush, codeBaseline);
            x += columnWidth;
        }

        if (kind != DiffGutterKind.OldSide)
        {
            DrawNumber(context, row.NewLineNumber, x, area.Y, columnWidth, numberBrush, codeBaseline);
            x += columnWidth;
        }

        if (row.Change != DiffRowChange.None)
        {
            DrawMark(context, row.Change, x, area.Y);
        }
    }

    private void DrawNumber(DrawingContext context, int number, double x, double top, double columnWidth, Brush brush, double codeBaseline)
    {
        if (number <= 0)
        {
            return;
        }

        FormattedText text = Format(number.ToString(CultureInfo.InvariantCulture), brush, NumberFamily, pane.NumberFontSize);
        double right = x + columnWidth - pane.NumberPadding.Right;
        context.DrawText(text, new Point(right - text.Width, top + codeBaseline - text.Baseline));
    }

    private void DrawMark(DrawingContext context, DiffRowChange change, double x, double top)
    {
        Brush mark = change == DiffRowChange.Added ? pane.AddedMarkBrush : pane.RemovedMarkBrush;
        FormattedText text = Format(change == DiffRowChange.Added ? AddedGlyph : RemovedGlyph, mark, pane.FontFamily, pane.FontSize);
        context.DrawText(text, new Point(x + ((pane.MarkWidth - text.Width) / 2), top));
    }

    private FormattedText Format(string text, Brush brush, FontFamily family, double size)
    {
        var typeface = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush, dpi);
    }

    private void OnVisualLinesChanged(object? sender, EventArgs e)
    {
        InvalidateVisual();
    }
}
