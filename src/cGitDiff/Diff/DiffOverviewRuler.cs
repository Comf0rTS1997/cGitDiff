using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace cGitDiff.Diff;

/// <summary>The strip beside a diff that marks every change in proportion to the whole file and jumps to one when clicked.</summary>
public sealed class DiffOverviewRuler : FrameworkElement
{
    public static readonly DependencyProperty AddedBrushProperty = BrushProperty(nameof(AddedBrush));
    public static readonly DependencyProperty RemovedBrushProperty = BrushProperty(nameof(RemovedBrush));
    public static readonly DependencyProperty ModifiedBrushProperty = BrushProperty(nameof(ModifiedBrush));
    public static readonly DependencyProperty TrackBrushProperty = BrushProperty(nameof(TrackBrush));
    public static readonly DependencyProperty DividerBrushProperty = BrushProperty(nameof(DividerBrush));

    private const string AddedKey = "AddMarkBrush";
    private const string RemovedKey = "DelMarkBrush";
    private const string ModifiedKey = "RulerModifiedBrush";
    private const string TrackKey = "CardBrush";
    private const string DividerKey = "DividerBrush";
    private const double DividerWidth = 1;
    private const double MinMarkHeight = 3;
    private const double MarkInset = 2;

    private IReadOnlyList<DiffRulerMark> marks = [];
    private int rowCount;

    public DiffOverviewRuler()
    {
        SetResourceReference(AddedBrushProperty, AddedKey);
        SetResourceReference(RemovedBrushProperty, RemovedKey);
        SetResourceReference(ModifiedBrushProperty, ModifiedKey);
        SetResourceReference(TrackBrushProperty, TrackKey);
        SetResourceReference(DividerBrushProperty, DividerKey);
    }

    public Brush AddedBrush => (Brush)GetValue(AddedBrushProperty);

    public Brush RemovedBrush => (Brush)GetValue(RemovedBrushProperty);

    public Brush ModifiedBrush => (Brush)GetValue(ModifiedBrushProperty);

    /// <summary>The fill of the whole strip; a brush, even a clear one, is what makes every point of the ruler clickable.</summary>
    public Brush TrackBrush => (Brush)GetValue(TrackBrushProperty);

    public Brush DividerBrush => (Brush)GetValue(DividerBrushProperty);

    /// <summary>Raised with the row under the pointer when the user clicks or drags on the ruler.</summary>
    public event EventHandler<int>? RowRequested;

    public void SetMarks(IReadOnlyList<DiffRulerMark> newMarks, int newRowCount)
    {
        marks = newMarks;
        rowCount = newRowCount;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        drawingContext.DrawRectangle(TrackBrush, null, new Rect(0, 0, ActualWidth, ActualHeight));
        drawingContext.DrawRectangle(DividerBrush, null, new Rect(0, 0, DividerWidth, ActualHeight));

        if (rowCount == 0)
        {
            return;
        }

        double scale = ActualHeight / rowCount;

        foreach (DiffRulerMark mark in marks)
        {
            double height = Math.Max(MinMarkHeight, mark.Length * scale);
            var area = new Rect(MarkInset, mark.Row * scale, Math.Max(0, ActualWidth - (2 * MarkInset)), height);
            drawingContext.DrawRectangle(BrushOf(mark.Kind), null, area);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        CaptureMouse();
        RequestRowAt(e.GetPosition(this).Y);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
        {
            RequestRowAt(e.GetPosition(this).Y);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    internal void RequestRowAt(double y)
    {
        if (rowCount == 0 || ActualHeight <= 0)
        {
            return;
        }

        int row = (int)Math.Clamp(y / ActualHeight * rowCount, 0, rowCount - 1);
        RowRequested?.Invoke(this, row);
    }

    private Brush BrushOf(DiffRulerKind kind)
    {
        return kind switch
        {
            DiffRulerKind.Added => AddedBrush,
            DiffRulerKind.Removed => RemovedBrush,
            _ => ModifiedBrush,
        };
    }

    private static DependencyProperty BrushProperty(string name)
    {
        return DependencyProperty.Register(name, typeof(Brush), typeof(DiffOverviewRuler), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));
    }
}
