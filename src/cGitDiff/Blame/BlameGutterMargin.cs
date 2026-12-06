using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using cGitDiff.Core.Blame;
using cGitDiff.History;
using cGitDiff.Themes;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace cGitDiff.Blame;

/// <summary>The gutter of the blame editor: commit id, author, age and message once per block, an age bar on every line and the line numbers.</summary>
public sealed class BlameGutterMargin : AbstractMargin
{
    private const int ShaLength = 7;
    private const string MeasureDigit = "0";
    private const string UncommittedSha = "·······";
    private const string UncommittedAuthor = "Not committed yet";
    private const string LabelFormat = "{0} {1} · {2} · {3}";
    private const string UncommittedLabelFormat = "{0} {1}";
    private const string ShaKey = "AccentTextBrush";
    private const string TextKey = "T2Brush";
    private const string NumberKey = "T3Brush";
    private const string BarKey = "AccentBrush";
    private const string ChromeFamilyKey = "ChromeFontFamily";
    private const string MonoFamilyKey = "MonoFontFamily";
    private const string LabelSizeKey = "FontSizeCaption";
    private const string NumberSizeKey = "BlameLineNumberFontSize";
    private const string GutterWidthKey = "BlameGutterWidth";
    private const string GutterPaddingKey = "BlameGutterPadding";
    private const string BarWidthKey = "BlameAgeBarWidth";
    private const string NumberMinWidthKey = "BlameLineNumberMinWidth";
    private const string NumberPaddingKey = "BlameLineNumberPadding";

    private static readonly DependencyProperty ShaBrushProperty = Register<Brush>("ShaBrush");
    private static readonly DependencyProperty TextBrushProperty = Register<Brush>("TextBrush");
    private static readonly DependencyProperty NumberBrushProperty = Register<Brush>("NumberBrush");
    private static readonly DependencyProperty BarBrushProperty = Register<Brush>("BarBrush");
    private static readonly DependencyProperty ChromeFamilyProperty = Register<FontFamily>("ChromeFamily");
    private static readonly DependencyProperty MonoFamilyProperty = Register<FontFamily>("MonoFamily");

    private readonly TextEditor editor;
    private readonly BlameLineHighlightRenderer rows;
    private BlameLineMap? map;
    private DateTimeOffset now;
    private int hoveredLine;

    public BlameGutterMargin(TextEditor editor, BlameLineHighlightRenderer rows)
    {
        this.editor = editor;
        this.rows = rows;
        SetResourceReference(ShaBrushProperty, ShaKey);
        SetResourceReference(TextBrushProperty, TextKey);
        SetResourceReference(NumberBrushProperty, NumberKey);
        SetResourceReference(BarBrushProperty, BarKey);
        SetResourceReference(ChromeFamilyProperty, ChromeFamilyKey);
        SetResourceReference(MonoFamilyProperty, MonoFamilyKey);
    }

    /// <summary>Raised with the 1-based line under the pointer, or 0 when the pointer left the annotated lines.</summary>
    public event EventHandler<BlameMarginHoverEventArgs>? HoverChanged;

    /// <summary>Raised when the user clicks the gutter of an annotated line.</summary>
    public event EventHandler<BlameMarginHoverEventArgs>? LineClicked;

    /// <summary>How many annotated lines the last render drew labels or bars for; tests read it to see that rendering ran.</summary>
    internal int DrawnLines { get; private set; }

    /// <summary>How many line numbers the last render drew; tests read it to see that an empty page shows none.</summary>
    internal int DrawnNumbers { get; private set; }

    // The numbers use the code font as saved, because the font the editor draws with is wrapped to the row height.
    private FontFamily NumberFamily => ThemeCodeRows.SourceFamilyOf(editor) ?? editor.FontFamily;

    private double LabelWidth => Metric(GutterWidthKey);

    private double LabelAndBarWidth => LabelWidth + Metric(BarWidthKey);

    public void Bind(BlameLineMap? lines, DateTimeOffset reference)
    {
        map = lines;
        now = reference;
        hoveredLine = 0;
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        return new Size(LabelAndBarWidth + NumberColumnWidth(), 0);
    }

    protected override void OnTextViewChanged(TextView oldTextView, TextView newTextView)
    {
        if (oldTextView is not null)
        {
            oldTextView.VisualLinesChanged -= OnViewChanged;
            oldTextView.ScrollOffsetChanged -= OnViewChanged;
        }

        base.OnTextViewChanged(oldTextView!, newTextView);

        if (newTextView is not null)
        {
            newTextView.VisualLinesChanged += OnViewChanged;
            newTextView.ScrollOffsetChanged += OnViewChanged;
        }

        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        // A transparent fill makes the empty rows of the gutter hit-testable.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        TextView? view = TextView;
        DrawnLines = 0;
        DrawnNumbers = 0;

        if (map is null || view is null || !view.VisualLinesValid)
        {
            return;
        }

        double numberWidth = NumberColumnWidth();

        // A page with no text, such as the missing-file state, has no lines to number even though the editor still shows an empty first row.
        bool hasLines = map.LineCount > 0;

        foreach (VisualLine visual in view.VisualLines)
        {
            int line = visual.FirstDocumentLine.LineNumber;
            var area = new Rect(0, visual.VisualTop - view.VerticalOffset, ActualWidth, visual.Height);

            if (hasLines)
            {
                DrawLineNumber(drawingContext, line, area, numberWidth, view.DefaultBaseline);
                DrawnNumbers++;
            }

            if (map.ChunkAt(line) is { } chunk)
            {
                DrawAnnotation(drawingContext, chunk.Commit, line, area, view.DefaultBaseline);
                DrawnLines++;
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point position = e.GetPosition(this);
        Rect bounds = Rect.Empty;
        int line = position.X < LabelAndBarWidth ? LineAt(position.Y, out bounds) : 0;

        if (line != hoveredLine)
        {
            hoveredLine = line;
            HoverChanged?.Invoke(this, new BlameMarginHoverEventArgs(line, bounds));
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);

        if (hoveredLine != 0)
        {
            hoveredLine = 0;
            HoverChanged?.Invoke(this, new BlameMarginHoverEventArgs(0, Rect.Empty));
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Point position = e.GetPosition(this);

        if (position.X >= LabelAndBarWidth)
        {
            return;
        }

        int line = LineAt(position.Y, out Rect bounds);

        if (line != 0)
        {
            LineClicked?.Invoke(this, new BlameMarginHoverEventArgs(line, bounds));
            e.Handled = true;
        }
    }

    private static DependencyProperty Register<T>(string name)
    {
        return DependencyProperty.Register(name, typeof(T), typeof(BlameGutterMargin), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    }

    private double Metric(string key)
    {
        return (double)FindResource(key);
    }

    private double NumberColumnWidth()
    {
        int digits = (editor.Document?.LineCount ?? 1).ToString(CultureInfo.InvariantCulture).Length;
        double text = (digits * Format(MeasureDigit, Brushes.Black, NumberFamily, Metric(NumberSizeKey)).Width) + (2 * Metric(NumberPaddingKey));
        return Math.Max(Metric(NumberMinWidthKey), text);
    }

    private int LineAt(double y, out Rect bounds)
    {
        bounds = Rect.Empty;
        TextView? view = TextView;

        if (map is null || view is null || !view.VisualLinesValid)
        {
            return 0;
        }

        DocumentLine? documentLine = view.GetDocumentLineByVisualTop(y + view.VerticalOffset);

        if (documentLine is null || map.ChunkAt(documentLine.LineNumber) is null)
        {
            return 0;
        }

        VisualLine visual = view.GetOrConstructVisualLine(documentLine);
        bounds = new Rect(0, visual.VisualTop - view.VerticalOffset, ActualWidth, visual.Height);
        return documentLine.LineNumber;
    }

    private void DrawAnnotation(DrawingContext context, BlameCommit commit, int line, Rect area, double baseline)
    {
        if (rows.IsHighlighted(commit))
        {
            context.DrawRectangle(rows.HighlightBrush, null, area);
        }

        DrawBar(context, commit, area);

        if (!map!.IsBlockStart(line))
        {
            return;
        }

        if (rows.SeparatorBrush is { } separator)
        {
            context.DrawRectangle(separator, null, new Rect(area.X, area.Y, area.Width, BlameLineHighlightRenderer.SeparatorThickness));
        }

        DrawLabel(context, commit, area, baseline);
    }

    private void DrawBar(DrawingContext context, BlameCommit commit, Rect area)
    {
        context.PushOpacity(BlameAgeOpacity.Values[map!.AgeBucketOf(commit)]);
        context.DrawRectangle((Brush?)GetValue(BarBrushProperty), null, new Rect(LabelWidth, area.Y, Metric(BarWidthKey), area.Height));
        context.Pop();
    }

    private void DrawLabel(DrawingContext context, BlameCommit commit, Rect area, double baseline)
    {
        double padding = Metric(GutterPaddingKey);
        string sha = commit.IsUncommitted ? UncommittedSha : commit.Id.ToShortString(ShaLength);
        string text = commit.IsUncommitted
            ? string.Format(CultureInfo.InvariantCulture, UncommittedLabelFormat, sha, UncommittedAuthor)
            : string.Format(CultureInfo.InvariantCulture, LabelFormat, sha, commit.AuthorName, HistoryTimeText.Age(commit.AuthorTime, now), commit.Summary);
        FormattedText label = Format(text, (Brush?)GetValue(TextBrushProperty), (FontFamily)GetValue(ChromeFamilyProperty), Metric(LabelSizeKey));
        label.MaxTextWidth = Math.Max(0, LabelWidth - (2 * padding));
        label.MaxLineCount = 1;
        label.Trimming = TextTrimming.CharacterEllipsis;
        label.SetFontFamily((FontFamily)GetValue(MonoFamilyProperty), 0, sha.Length);
        label.SetForegroundBrush((Brush?)GetValue(ShaBrushProperty), 0, sha.Length);
        context.DrawText(label, new Point(padding, area.Y + baseline - label.Baseline));
    }

    private void DrawLineNumber(DrawingContext context, int line, Rect area, double columnWidth, double baseline)
    {
        FormattedText number = Format(line.ToString(CultureInfo.InvariantCulture), (Brush?)GetValue(NumberBrushProperty), NumberFamily, Metric(NumberSizeKey));
        double right = LabelAndBarWidth + columnWidth - Metric(NumberPaddingKey);
        context.DrawText(number, new Point(right - number.Width, area.Y + baseline - number.Baseline));
    }

    private FormattedText Format(string text, Brush? brush, FontFamily family, double size)
    {
        var typeface = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush ?? Brushes.Gray, dpi);
    }

    private void OnViewChanged(object? sender, EventArgs e)
    {
        InvalidateVisual();
    }
}

/// <summary>The line the pointer is over in the blame gutter and where that line is drawn, relative to the gutter.</summary>
public sealed class BlameMarginHoverEventArgs : EventArgs
{
    public BlameMarginHoverEventArgs(int line, Rect bounds)
    {
        Line = line;
        Bounds = bounds;
    }

    public int Line { get; }

    public Rect Bounds { get; }
}
