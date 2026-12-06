using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>Draws one chunk of the map into a frozen drawing: edges and nodes batched into a few geometries per class, then labels, so the cost grows with the visible part only.</summary>
public sealed partial class HistoryGlobalChunkRenderer
{
    private const double SearchDimOpacity = 0.35;
    private const double BisectDimOpacity = 0.6;
    private const double NodeDimOpacity = 0.25;
    private const double OutlineThickness = 1.5;
    private const double HeadRingThickness = 2.5;
    private const double MarkerRingThickness = 2;
    private const double MarkerRingGap = 3;
    private const double StashCornerRadius = 3;
    private const int ClassCount = 6;

    private static readonly HistoryGlobalNodeClass[] DrawOrder =
    [
        HistoryGlobalNodeClass.Other,
        HistoryGlobalNodeClass.Lost,
        HistoryGlobalNodeClass.Stash,
        HistoryGlobalNodeClass.Default,
        HistoryGlobalNodeClass.Current,
        HistoryGlobalNodeClass.Uncommitted,
    ];

    private readonly HistoryGlobalPalette palette;
    private readonly HistoryGlobalGlyphText text;

    public HistoryGlobalChunkRenderer(HistoryGlobalPalette palette, HistoryGlobalGlyphText text)
    {
        this.palette = palette;
        this.text = text;
    }

    public HistoryGlobalPalette Palette => palette;

    /// <summary>Draws one node on its own, as the hover effect does at a larger radius.</summary>
    public void DrawNode(DrawingContext context, HistoryGlobalNodeClass nodeClass, bool isHead, double x, double y, double radius, HistoryGlobalLod lod)
    {
        if (ShapeOf(nodeClass, x, y, radius) is { } geometry)
        {
            context.DrawGeometry(NodeFillBrush(nodeClass, isHead), NodePen(nodeClass, isHead, lod), geometry);
        }
    }

    /// <summary>The outline of one node: a circle, or the rounded square of a stash.</summary>
    internal static StreamGeometry? ShapeOf(HistoryGlobalNodeClass nodeClass, double x, double y, double radius)
    {
        var batch = new GeometryBatch();
        AddShape(batch.Context, nodeClass, x, y, radius);
        return batch.Finish();
    }

    /// <summary>Draws what the list holds, clipped to the chunk; labels whose left edge lies in the chunk are drawn whole, even past its right edge.</summary>
    public DrawingGroup Render(HistoryGlobalDrawList list, HistoryGlobalLod lod, Rect chunk, double pixelsPerDip)
    {
        var group = new DrawingGroup();

        using (DrawingContext context = group.Open())
        {
            var clip = new RectangleGeometry(chunk);
            clip.Freeze();
            context.PushClip(clip);

            if (lod.Mode == HistoryGlobalLodMode.Overview)
            {
                DrawRuns(context, list, lod);
            }
            else
            {
                DrawEdges(context, list, lod);
                DrawNodes(context, list, lod);
            }

            context.Pop();

            if (lod.ShowsLabels)
            {
                DrawLabels(context, list, chunk, pixelsPerDip);
            }
        }

        group.Freeze();
        return group;
    }

    private void DrawEdges(DrawingContext context, HistoryGlobalDrawList list, HistoryGlobalLod lod)
    {
        var batches = new GeometryBatch[ClassCount];
        var sinks = new BatchSink[ClassCount];

        foreach (HistoryGlobalEdgeDraw edge in list.Edges)
        {
            int index = (int)edge.Class;
            batches[index] ??= new GeometryBatch();
            sinks[index] ??= new BatchSink(batches[index].Context);
            HistoryGlobalEdgeGeometry.Trace(edge, sinks[index]);
        }

        double opacity = list.IsSearching ? SearchDimOpacity : list.IsBisecting ? BisectDimOpacity : 1;
        context.PushOpacity(opacity);

        foreach (HistoryGlobalNodeClass nodeClass in DrawOrder)
        {
            StreamGeometry? geometry = batches[(int)nodeClass]?.Finish();

            if (geometry is not null)
            {
                context.DrawGeometry(null, EdgePen(nodeClass, lod), geometry);
            }
        }

        context.Pop();
    }

    private void DrawNodes(DrawingContext context, HistoryGlobalDrawList list, HistoryGlobalLod lod)
    {
        double radius = lod.NodeRadius;
        var batches = new GeometryBatch[ClassCount * 2 * 2];
        var hits = new GeometryBatch();
        var bisect = new GeometryBatch();

        foreach (HistoryGlobalNodeDraw node in list.Nodes)
        {
            bool dimmed = IsDimmed(node.Flags, list);
            bool head = node.Flags.HasFlag(HistoryGlobalNodeFlags.Head);
            int index = (((int)node.Class * 2) + (head ? 1 : 0)) * 2 + (dimmed ? 1 : 0);
            batches[index] ??= new GeometryBatch();
            AddShape(batches[index].Context, node.Class, node.X, node.Y, radius);
            AddMarkers(node, radius, lod, hits, bisect);
        }

        for (int dim = 1; dim >= 0; dim--)
        {
            DrawNodeBatches(context, batches, lod, dim == 1);
        }

        DrawMarker(context, hits.Finish(), palette.SearchHit, lod);
        DrawMarker(context, bisect.Finish(), palette.BisectRange, lod);
    }

    private void DrawNodeBatches(DrawingContext context, GeometryBatch?[] batches, HistoryGlobalLod lod, bool dimmed)
    {
        if (dimmed)
        {
            context.PushOpacity(NodeDimOpacity);
        }

        foreach (HistoryGlobalNodeClass nodeClass in DrawOrder)
        {
            for (int head = 0; head < 2; head++)
            {
                int index = (((int)nodeClass * 2) + head) * 2 + (dimmed ? 1 : 0);
                StreamGeometry? geometry = batches[index]?.Finish();

                if (geometry is not null)
                {
                    context.DrawGeometry(NodeFillBrush(nodeClass, head == 1), NodePen(nodeClass, head == 1, lod), geometry);
                }
            }
        }

        if (dimmed)
        {
            context.Pop();
        }
    }

    private void AddMarkers(HistoryGlobalNodeDraw node, double radius, HistoryGlobalLod lod, GeometryBatch hits, GeometryBatch bisect)
    {
        double ring = radius + (MarkerRingGap / lod.NominalZoom);

        if (node.Flags.HasFlag(HistoryGlobalNodeFlags.Hit))
        {
            AddCircle(hits.Context, node.X, node.Y, ring);
        }

        if (node.Flags.HasFlag(HistoryGlobalNodeFlags.InBisect))
        {
            AddCircle(bisect.Context, node.X, node.Y, ring);
        }
    }

    private void DrawMarker(DrawingContext context, StreamGeometry? geometry, Brush brush, HistoryGlobalLod lod)
    {
        if (geometry is null)
        {
            return;
        }

        context.DrawGeometry(null, FrozenPen(brush, MarkerRingThickness / lod.NominalZoom, null), geometry);
    }

    private static bool IsDimmed(HistoryGlobalNodeFlags flags, HistoryGlobalDrawList list)
    {
        if (list.IsSearching && !flags.HasFlag(HistoryGlobalNodeFlags.Hit))
        {
            return true;
        }

        return list.IsBisecting && !flags.HasFlag(HistoryGlobalNodeFlags.InBisect);
    }

    private Brush NodeFillBrush(HistoryGlobalNodeClass nodeClass, bool isHead)
    {
        bool hollow = isHead || nodeClass is HistoryGlobalNodeClass.Lost or HistoryGlobalNodeClass.Stash or HistoryGlobalNodeClass.Uncommitted;
        return hollow ? palette.NodeFill : palette.NodeBrush(nodeClass);
    }

    private Pen CreateNodePen(HistoryGlobalNodeClass nodeClass, bool isHead, HistoryGlobalLod lod)
    {
        double nominal = lod.NominalZoom;

        if (isHead)
        {
            return FrozenPen(palette.NodeBrush(nodeClass), HeadRingThickness / nominal, null);
        }

        return nodeClass switch
        {
            HistoryGlobalNodeClass.Lost => FrozenPen(palette.NodeBrush(nodeClass), OutlineThickness / nominal, HistoryGlobalDashes.Lost),
            HistoryGlobalNodeClass.Stash => FrozenPen(palette.NodeBrush(nodeClass), MarkerRingThickness / nominal, null),
            HistoryGlobalNodeClass.Uncommitted => FrozenPen(palette.NodeBrush(nodeClass), MarkerRingThickness / nominal, HistoryGlobalDashes.Uncommitted),
            _ => FrozenPen(palette.NodeFill, OutlineThickness / nominal, null),
        };
    }

    private Pen EdgePen(HistoryGlobalNodeClass nodeClass, HistoryGlobalLod lod)
    {
        DashStyle? dashes = nodeClass switch
        {
            HistoryGlobalNodeClass.Stash => HistoryGlobalDashes.Stash,
            HistoryGlobalNodeClass.Lost => HistoryGlobalDashes.LostEdge,
            HistoryGlobalNodeClass.Uncommitted => HistoryGlobalDashes.Uncommitted,
            _ => null,
        };

        return FrozenPen(palette.EdgeBrush(nodeClass), lod.EdgeThickness, dashes);
    }

    private void DrawRuns(DrawingContext context, HistoryGlobalDrawList list, HistoryGlobalLod lod)
    {
        var batches = new GeometryBatch[ClassCount];
        var hits = new GeometryBatch();
        var bisect = new GeometryBatch();

        foreach (HistoryGlobalRunDraw run in list.Runs)
        {
            batches[(int)run.Class] ??= new GeometryBatch();
            AddLine(batches[(int)run.Class].Context, run);

            if (run.Flags.HasFlag(HistoryGlobalNodeFlags.Hit))
            {
                AddLine(hits.Context, run);
            }

            if (run.Flags.HasFlag(HistoryGlobalNodeFlags.InBisect))
            {
                AddLine(bisect.Context, run);
            }
        }

        double opacity = list.IsSearching ? SearchDimOpacity : list.IsBisecting ? BisectDimOpacity : 1;
        context.PushOpacity(opacity);

        foreach (HistoryGlobalNodeClass nodeClass in DrawOrder)
        {
            StreamGeometry? geometry = batches[(int)nodeClass]?.Finish();

            if (geometry is not null)
            {
                context.DrawGeometry(null, FrozenPen(palette.EdgeBrush(nodeClass), lod.RunThickness, null), geometry);
            }
        }

        context.Pop();
        DrawMarker(context, hits.Finish(), palette.SearchHit, lod);
        DrawMarker(context, bisect.Finish(), palette.BisectRange, lod);
    }

    private static void AddLine(StreamGeometryContext context, HistoryGlobalRunDraw run)
    {
        context.BeginFigure(new Point(run.X0, run.Y), false, false);
        context.LineTo(new Point(run.X1, run.Y), true, false);
    }

    private static void AddShape(StreamGeometryContext context, HistoryGlobalNodeClass nodeClass, double x, double y, double radius)
    {
        if (nodeClass != HistoryGlobalNodeClass.Stash)
        {
            AddCircle(context, x, y, radius);
            return;
        }

        AddRoundedSquare(context, x, y, radius);
    }

    private static void AddRoundedSquare(StreamGeometryContext context, double x, double y, double radius)
    {
        double corner = StashCornerRadius * radius / HistoryGlobalMetrics.NodeRadius;
        double left = x - radius;
        double right = x + radius;
        double top = y - radius;
        double bottom = y + radius;
        var arc = new Size(corner, corner);
        context.BeginFigure(new Point(left + corner, top), true, true);
        context.LineTo(new Point(right - corner, top), true, false);
        context.ArcTo(new Point(right, top + corner), arc, 0, false, SweepDirection.Clockwise, true, false);
        context.LineTo(new Point(right, bottom - corner), true, false);
        context.ArcTo(new Point(right - corner, bottom), arc, 0, false, SweepDirection.Clockwise, true, false);
        context.LineTo(new Point(left + corner, bottom), true, false);
        context.ArcTo(new Point(left, bottom - corner), arc, 0, false, SweepDirection.Clockwise, true, false);
        context.LineTo(new Point(left, top + corner), true, false);
        context.ArcTo(new Point(left + corner, top), arc, 0, false, SweepDirection.Clockwise, true, false);
    }

    private static void AddCircle(StreamGeometryContext context, double x, double y, double radius)
    {
        var size = new Size(radius, radius);
        context.BeginFigure(new Point(x - radius, y), true, true);
        context.ArcTo(new Point(x + radius, y), size, 0, false, SweepDirection.Clockwise, true, false);
        context.ArcTo(new Point(x - radius, y), size, 0, false, SweepDirection.Clockwise, true, false);
    }

    private static Pen FrozenPen(Brush brush, double thickness, DashStyle? dashes)
    {
        var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

        if (dashes is not null)
        {
            pen.DashStyle = dashes;
            pen.DashCap = PenLineCap.Flat;
        }

        pen.Freeze();
        return pen;
    }

    /// <summary>A lazily opened stream geometry that collects every shape of one style.</summary>
    private sealed class GeometryBatch
    {
        private StreamGeometry? geometry;
        private StreamGeometryContext? context;

        public StreamGeometryContext Context
        {
            get
            {
                if (context is null)
                {
                    geometry = new StreamGeometry();
                    context = geometry.Open();
                }

                return context;
            }
        }

        public StreamGeometry? Finish()
        {
            if (context is null || geometry is null)
            {
                return null;
            }

            context.Close();
            context = null;
            geometry.Freeze();
            StreamGeometry finished = geometry;
            geometry = null;
            return finished;
        }
    }

    private sealed class BatchSink : IHistoryGlobalPathSink
    {
        private readonly StreamGeometryContext context;

        public BatchSink(StreamGeometryContext context)
        {
            this.context = context;
        }

        public void MoveTo(double x, double y)
        {
            context.BeginFigure(new Point(x, y), false, false);
        }

        public void LineTo(double x, double y)
        {
            context.LineTo(new Point(x, y), true, false);
        }

        public void CubicTo(double x1, double y1, double x2, double y2, double x3, double y3)
        {
            context.BezierTo(new Point(x1, y1), new Point(x2, y2), new Point(x3, y3), true, false);
        }
    }
}

/// <summary>The dash patterns of the dashed shapes, in multiples of the pen thickness.</summary>
internal static class HistoryGlobalDashes
{
    public static DashStyle Stash { get; } = Frozen(1, 1.5);

    public static DashStyle LostEdge { get; } = Frozen(2, 1.5);

    public static DashStyle Lost { get; } = Frozen(1.5, 1);

    public static DashStyle Uncommitted { get; } = Frozen(1.5, 1.5);

    private static DashStyle Frozen(double dash, double gap)
    {
        var style = new DashStyle([dash, gap], 0);
        style.Freeze();
        return style;
    }
}
