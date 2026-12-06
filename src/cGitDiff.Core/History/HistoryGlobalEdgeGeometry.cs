namespace cGitDiff.Core.History;

/// <summary>Receives the pieces of an edge path; the canvas writes a stream geometry, tests sample points.</summary>
public interface IHistoryGlobalPathSink
{
    void MoveTo(double x, double y);

    void LineTo(double x, double y);

    void CubicTo(double x1, double y1, double x2, double y2, double x3, double y3);
}

/// <summary>The shape of a child-to-parent edge: it travels in its own lane and bends next to the child (merge in) and next to the parent (fork).</summary>
public static class HistoryGlobalEdgeGeometry
{
    private const double Half = 2;

    public static void Trace(in HistoryGlobalEdgeDraw edge, IHistoryGlobalPathSink sink)
    {
        double dx = HistoryGlobalMetrics.ColumnWidth;
        double xc = edge.ChildX;
        double yc = edge.ChildY;
        sink.MoveTo(xc, yc);

        if (edge.IsCut)
        {
            sink.LineTo(edge.ParentX, yc);
            return;
        }

        double xp = edge.ParentX;
        double yp = edge.ParentY;
        double yt = edge.TravelY;

        if (xc - xp <= dx)
        {
            sink.CubicTo(xc - (dx / Half), yc, xp + (dx / Half), yp, xp, yp);
            return;
        }

        if (yc != yt)
        {
            sink.CubicTo(xc - (dx / Half), yc, xc - (dx / Half), yt, xc - dx, yt);
        }

        if (yt == yp)
        {
            sink.LineTo(xp, yt);
            return;
        }

        sink.LineTo(xp + dx, yt);
        sink.CubicTo(xp + (dx / Half), yt, xp + (dx / Half), yp, xp, yp);
    }
}
