using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>Draws the lane segments and the node of one commit row with DrawingContext, so a row costs no visual children.</summary>
public sealed class HistoryGraphCell : FrameworkElement
{
    private const double Half = 0.5;
    private const double IncomingNearFactor = 0.9;
    private const double IncomingFarFactor = 0.3;
    private const double OutgoingNearInset = 2;
    private const double OutgoingFarOffset = 4;
    private const double DashLength = 1;
    private const double DashGap = 2;
    private const double UncommittedDashLength = 1;
    private const double UncommittedDashGap = 1;

    public static readonly DependencyProperty LayoutProperty = Register(nameof(Layout), typeof(HistoryGraphLayout), null, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty CommitIndexProperty = Register(nameof(CommitIndex), typeof(int), HistoryRowViewModel.NoCommit, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty IsHeadProperty = Register(nameof(IsHead), typeof(bool), false, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty IsUncommittedProperty = Register(nameof(IsUncommitted), typeof(bool), false, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty LaneCountProperty = Register(nameof(LaneCount), typeof(int), 1, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty MetricsProperty = Register(nameof(Metrics), typeof(HistoryGraphMetrics), null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty NodeOutlineBrushProperty = Register(nameof(NodeOutlineBrush), typeof(Brush), null, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty UncommittedBrushProperty = Register(nameof(UncommittedBrush), typeof(Brush), null, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty Lane0BrushProperty = Register(nameof(Lane0Brush), typeof(Brush), null, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty Lane1BrushProperty = Register(nameof(Lane1Brush), typeof(Brush), null, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty Lane2BrushProperty = Register(nameof(Lane2Brush), typeof(Brush), null, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty Lane3BrushProperty = Register(nameof(Lane3Brush), typeof(Brush), null, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty Lane4BrushProperty = Register(nameof(Lane4Brush), typeof(Brush), null, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty Lane5BrushProperty = Register(nameof(Lane5Brush), typeof(Brush), null, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty Lane6BrushProperty = Register(nameof(Lane6Brush), typeof(Brush), null, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty Lane7BrushProperty = Register(nameof(Lane7Brush), typeof(Brush), null, FrameworkPropertyMetadataOptions.AffectsRender);

    private static readonly DependencyProperty[] LaneBrushProperties =
    [
        Lane0BrushProperty, Lane1BrushProperty, Lane2BrushProperty, Lane3BrushProperty,
        Lane4BrushProperty, Lane5BrushProperty, Lane6BrushProperty, Lane7BrushProperty,
    ];

    private static readonly Dictionary<(double From, double To, double Height, bool Outgoing), Geometry> Curves = [];
    private static readonly DashStyle CutDashes = CreateDashes(DashLength, DashGap);
    private static readonly DashStyle UncommittedDashes = CreateDashes(UncommittedDashLength, UncommittedDashGap);

    private Pen?[] lanePens = new Pen?[HistoryGraphLayoutOptions.LaneColourCount];
    private Pen? outlinePen;
    private Pen?[] cutPens = new Pen?[HistoryGraphLayoutOptions.LaneColourCount];

    public HistoryGraphLayout? Layout
    {
        get => (HistoryGraphLayout?)GetValue(LayoutProperty);
        set => SetValue(LayoutProperty, value);
    }

    public int CommitIndex
    {
        get => (int)GetValue(CommitIndexProperty);
        set => SetValue(CommitIndexProperty, value);
    }

    public bool IsHead
    {
        get => (bool)GetValue(IsHeadProperty);
        set => SetValue(IsHeadProperty, value);
    }

    public bool IsUncommitted
    {
        get => (bool)GetValue(IsUncommittedProperty);
        set => SetValue(IsUncommittedProperty, value);
    }

    public int LaneCount
    {
        get => (int)GetValue(LaneCountProperty);
        set => SetValue(LaneCountProperty, value);
    }

    public HistoryGraphMetrics? Metrics
    {
        get => (HistoryGraphMetrics?)GetValue(MetricsProperty);
        set => SetValue(MetricsProperty, value);
    }

    public Brush? NodeOutlineBrush
    {
        get => (Brush?)GetValue(NodeOutlineBrushProperty);
        set => SetValue(NodeOutlineBrushProperty, value);
    }

    public Brush? UncommittedBrush
    {
        get => (Brush?)GetValue(UncommittedBrushProperty);
        set => SetValue(UncommittedBrushProperty, value);
    }

    public Brush? Lane0Brush
    {
        get => (Brush?)GetValue(Lane0BrushProperty);
        set => SetValue(Lane0BrushProperty, value);
    }

    public Brush? Lane1Brush
    {
        get => (Brush?)GetValue(Lane1BrushProperty);
        set => SetValue(Lane1BrushProperty, value);
    }

    public Brush? Lane2Brush
    {
        get => (Brush?)GetValue(Lane2BrushProperty);
        set => SetValue(Lane2BrushProperty, value);
    }

    public Brush? Lane3Brush
    {
        get => (Brush?)GetValue(Lane3BrushProperty);
        set => SetValue(Lane3BrushProperty, value);
    }

    public Brush? Lane4Brush
    {
        get => (Brush?)GetValue(Lane4BrushProperty);
        set => SetValue(Lane4BrushProperty, value);
    }

    public Brush? Lane5Brush
    {
        get => (Brush?)GetValue(Lane5BrushProperty);
        set => SetValue(Lane5BrushProperty, value);
    }

    public Brush? Lane6Brush
    {
        get => (Brush?)GetValue(Lane6BrushProperty);
        set => SetValue(Lane6BrushProperty, value);
    }

    public Brush? Lane7Brush
    {
        get => (Brush?)GetValue(Lane7BrushProperty);
        set => SetValue(Lane7BrushProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Metrics is not { } metrics)
        {
            return default;
        }

        double height = double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height;
        return new Size(metrics.Padding + (Math.Max(LaneCount, 1) * metrics.LaneWidth) + metrics.TrailingPadding, height);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (e.Property == MetricsProperty || e.Property == NodeOutlineBrushProperty || e.Property == UncommittedBrushProperty || Array.IndexOf(LaneBrushProperties, e.Property) >= 0)
        {
            lanePens = new Pen?[HistoryGraphLayoutOptions.LaneColourCount];
            outlinePen = null;
            cutPens = new Pen?[HistoryGraphLayoutOptions.LaneColourCount];
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Metrics is not { } metrics || ActualHeight <= 0)
        {
            return;
        }

        if (IsUncommitted)
        {
            DrawUncommittedNode(drawingContext, metrics);
            return;
        }

        if (Layout is not { } layout || CommitIndex < 0 || CommitIndex >= layout.RowCount)
        {
            return;
        }

        HistoryGraphRow row = layout.GetRow(CommitIndex);

        foreach (HistoryGraphSegment segment in row.Segments)
        {
            DrawSegment(drawingContext, metrics, segment);
        }

        DrawNode(drawingContext, metrics, row);
    }

    private static DependencyProperty Register(string name, Type type, object? defaultValue, FrameworkPropertyMetadataOptions options)
    {
        return DependencyProperty.Register(name, type, typeof(HistoryGraphCell), new FrameworkPropertyMetadata(defaultValue, options));
    }

    private static DashStyle CreateDashes(double length, double gap)
    {
        var dashes = new DashStyle([length, gap], 0);
        dashes.Freeze();
        return dashes;
    }

    private static double LaneX(HistoryGraphMetrics metrics, int lane)
    {
        return metrics.Padding + ((lane + Half) * metrics.LaneWidth);
    }

    private void DrawSegment(DrawingContext context, HistoryGraphMetrics metrics, HistoryGraphSegment segment)
    {
        double height = ActualHeight;
        double mid = height * Half;
        double from = LaneX(metrics, segment.From);
        double to = LaneX(metrics, segment.To);

        switch (segment.Kind)
        {
            case HistoryGraphSegmentKind.Through:
                context.DrawLine(PenOf(metrics, segment.Colour), new Point(from, 0), new Point(from, height));
                break;
            case HistoryGraphSegmentKind.Incoming:
                DrawEdge(context, metrics, segment.Colour, new Point(from, 0), new Point(to, mid), curve: from != to ? CurveOf(from, to, height, outgoing: false) : null);
                break;
            case HistoryGraphSegmentKind.Outgoing:
                DrawEdge(context, metrics, segment.Colour, new Point(from, mid), new Point(to, height), curve: from != to ? CurveOf(from, to, height, outgoing: true) : null);
                break;
            default:
                DrawCutStub(context, metrics, segment, from, mid, height);
                break;
        }
    }

    private void DrawEdge(DrawingContext context, HistoryGraphMetrics metrics, byte colour, Point start, Point end, Geometry? curve)
    {
        Pen pen = PenOf(metrics, colour);

        if (curve is null)
        {
            context.DrawLine(pen, start, end);
            return;
        }

        context.DrawGeometry(null, pen, curve);
    }

    private void DrawCutStub(DrawingContext context, HistoryGraphMetrics metrics, HistoryGraphSegment segment, double x, double mid, double height)
    {
        (double top, double bottom) = segment.Kind switch
        {
            HistoryGraphSegmentKind.CollapsedEnd => (0.0, mid),
            HistoryGraphSegmentKind.CollapsedStart => (mid, Math.Min(height, mid + metrics.CutStubLength)),
            _ => (Math.Max(0, mid - metrics.CutStubLength), mid),
        };

        context.PushOpacity(metrics.CutOpacity);
        context.DrawLine(CutPenOf(metrics, segment.Colour), new Point(x, top), new Point(x, bottom));
        context.Pop();
    }

    private void DrawNode(DrawingContext context, HistoryGraphMetrics metrics, HistoryGraphRow row)
    {
        var center = new Point(LaneX(metrics, row.NodeLane), ActualHeight * Half);
        Brush fill = LaneBrush(row.NodeColour) ?? Brushes.Gray;

        if (IsHead)
        {
            var ring = new Pen(fill, metrics.HeadRingThickness);
            context.DrawEllipse(NodeOutlineBrush, ring, center, metrics.HeadRingRadius, metrics.HeadRingRadius);
            context.DrawEllipse(fill, null, center, metrics.HeadDotRadius, metrics.HeadDotRadius);
            return;
        }

        double radius = row.IsMerge ? metrics.MergeNodeRadius : metrics.NodeRadius;
        context.DrawEllipse(fill, OutlinePen(metrics), center, radius, radius);
    }

    private void DrawUncommittedNode(DrawingContext context, HistoryGraphMetrics metrics)
    {
        var center = new Point(LaneX(metrics, 0), ActualHeight * Half);
        var pen = new Pen(UncommittedBrush ?? Brushes.Gray, metrics.LineThickness) { DashStyle = UncommittedDashes };
        context.DrawEllipse(null, pen, center, metrics.NodeRadius, metrics.NodeRadius);
    }

    private Pen PenOf(HistoryGraphMetrics metrics, int colour)
    {
        int index = colour % HistoryGraphLayoutOptions.LaneColourCount;
        return lanePens[index] ??= CreatePen(LaneBrush(index) ?? Brushes.Gray, metrics.LineThickness);
    }

    private Pen CutPenOf(HistoryGraphMetrics metrics, int colour)
    {
        int index = colour % HistoryGraphLayoutOptions.LaneColourCount;
        return cutPens[index] ??= new Pen(LaneBrush(index) ?? Brushes.Gray, metrics.LineThickness) { DashStyle = CutDashes };
    }

    private Pen? OutlinePen(HistoryGraphMetrics metrics)
    {
        return outlinePen ??= NodeOutlineBrush is null ? null : CreatePen(NodeOutlineBrush, metrics.OutlineThickness);
    }

    private Brush? LaneBrush(int colour)
    {
        return (Brush?)GetValue(LaneBrushProperties[colour % HistoryGraphLayoutOptions.LaneColourCount]);
    }

    private static Pen CreatePen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);

        if (pen.CanFreeze)
        {
            pen.Freeze();
        }

        return pen;
    }

    private static Geometry CurveOf(double from, double to, double height, bool outgoing)
    {
        var key = (from, to, height, outgoing);

        if (Curves.TryGetValue(key, out Geometry? cached))
        {
            return cached;
        }

        var geometry = new StreamGeometry();

        using (StreamGeometryContext context = geometry.Open())
        {
            double mid = height * Half;

            if (outgoing)
            {
                context.BeginFigure(new Point(from, mid), false, false);
                context.BezierTo(new Point(from, height - OutgoingNearInset), new Point(to, mid + OutgoingFarOffset), new Point(to, height), true, true);
            }
            else
            {
                context.BeginFigure(new Point(from, 0), false, false);
                context.BezierTo(new Point(from, mid * IncomingNearFactor), new Point(to, mid * IncomingFarFactor), new Point(to, mid), true, true);
            }
        }

        geometry.Freeze();
        Curves[key] = geometry;
        return geometry;
    }
}
