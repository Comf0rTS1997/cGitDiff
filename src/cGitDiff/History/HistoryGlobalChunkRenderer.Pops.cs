using System.Windows.Media;
using cGitDiff.Core.History;

namespace cGitDiff.History;

public sealed partial class HistoryGlobalChunkRenderer
{
    private const int MaxCachedEntries = 64;

    private readonly Dictionary<(bool IsSquare, double Radius), StreamGeometry> unitShapes = [];
    private readonly Dictionary<(HistoryGlobalNodeClass Class, double Thickness), Pen> ringPens = [];
    private readonly Dictionary<(HistoryGlobalNodeClass Class, bool IsHead, double Nominal), Pen> nodePens = [];

    /// <summary>Draws one node at a fraction of its size from a shape kept at the origin, so a pop needs no new geometry.</summary>
    public void DrawScaledNode(DrawingContext context, HistoryGlobalNodeClass nodeClass, bool isHead, double x, double y, double scale, HistoryGlobalLod lod)
    {
        StreamGeometry shape = UnitShapeOf(nodeClass, lod.NodeRadius);
        context.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
        context.DrawGeometry(NodeFillBrush(nodeClass, isHead), NodePen(nodeClass, isHead, lod), shape);
        context.Pop();
    }

    /// <summary>The pen of the ring around a popping node, kept for the next frame.</summary>
    public Pen RingPen(HistoryGlobalNodeClass nodeClass, double thickness)
    {
        if (!ringPens.TryGetValue((nodeClass, thickness), out Pen? pen))
        {
            pen = FrozenPen(palette.NodeBrush(nodeClass), thickness, null);
            KeepRoom(ringPens);
            ringPens[(nodeClass, thickness)] = pen;
        }

        return pen;
    }

    private StreamGeometry UnitShapeOf(HistoryGlobalNodeClass nodeClass, double radius)
    {
        bool isSquare = nodeClass == HistoryGlobalNodeClass.Stash;

        if (!unitShapes.TryGetValue((isSquare, radius), out StreamGeometry? shape))
        {
            shape = ShapeOf(nodeClass, 0, 0, radius)!;
            KeepRoom(unitShapes);
            unitShapes[(isSquare, radius)] = shape;
        }

        return shape;
    }

    private Pen NodePen(HistoryGlobalNodeClass nodeClass, bool isHead, HistoryGlobalLod lod)
    {
        var key = (nodeClass, isHead, lod.NominalZoom);

        if (!nodePens.TryGetValue(key, out Pen? pen))
        {
            pen = CreateNodePen(nodeClass, isHead, lod);
            KeepRoom(nodePens);
            nodePens[key] = pen;
        }

        return pen;
    }

    private static void KeepRoom<TKey, TValue>(Dictionary<TKey, TValue> cache)
        where TKey : notnull
    {
        if (cache.Count >= MaxCachedEntries)
        {
            cache.Clear();
        }
    }
}
