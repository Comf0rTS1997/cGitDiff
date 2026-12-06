using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

/// <summary>Checks the promise of the Global layout: no label rectangle meets another label, a node or an edge path.</summary>
public static class HistoryGlobalOverlapChecker
{
    private const int CurveSamples = 24;
    private const double Epsilon = 0.01;

    public static void AssertNoOverlap(HistoryGlobalDrawList list)
    {
        HistoryGlobalLabelDraw[] labels = list.Labels.ToArray();
        AssertLabelsApart(labels);
        AssertNodesClear(labels, list.Nodes);
        AssertEdgesClear(labels, list.Edges);
    }

    private static void AssertLabelsApart(HistoryGlobalLabelDraw[] labels)
    {
        for (int i = 0; i < labels.Length; i++)
        {
            for (int j = i + 1; j < labels.Length; j++)
            {
                Assert.False(RectsOverlap(labels[i], labels[j]), $"Labels of rows {labels[i].Row} and {labels[j].Row} overlap.");
            }
        }
    }

    private static void AssertNodesClear(HistoryGlobalLabelDraw[] labels, ReadOnlySpan<HistoryGlobalNodeDraw> nodes)
    {
        foreach (HistoryGlobalLabelDraw label in labels)
        {
            foreach (HistoryGlobalNodeDraw node in nodes)
            {
                double nearestX = Math.Clamp(node.X, label.Left, label.Left + label.Width);
                double nearestY = Math.Clamp(node.Y, label.Top, label.Top + HistoryGlobalMetrics.LabelHeight);
                double distance = Math.Sqrt(Math.Pow(node.X - nearestX, 2) + Math.Pow(node.Y - nearestY, 2));
                Assert.True(distance >= HistoryGlobalMetrics.NodeRadius, $"The label of row {label.Row} touches the node of row {node.Row}.");
            }
        }
    }

    private static void AssertEdgesClear(HistoryGlobalLabelDraw[] labels, ReadOnlySpan<HistoryGlobalEdgeDraw> edges)
    {
        foreach (HistoryGlobalEdgeDraw edge in edges)
        {
            var sampler = new EdgeSampler();
            HistoryGlobalEdgeGeometry.Trace(edge, sampler);

            foreach (HistoryGlobalLabelDraw label in labels)
            {
                foreach ((double x, double y) in sampler.Points)
                {
                    bool inside = x > label.Left + Epsilon && x < label.Left + label.Width - Epsilon
                        && y > label.Top + Epsilon && y < label.Top + HistoryGlobalMetrics.LabelHeight - Epsilon;

                    Assert.False(inside, $"An edge crosses the label of row {label.Row} at ({x:F1}, {y:F1}).");
                }
            }
        }
    }

    private static bool RectsOverlap(HistoryGlobalLabelDraw a, HistoryGlobalLabelDraw b)
    {
        return a.Left < b.Left + b.Width && b.Left < a.Left + a.Width
            && a.Top < b.Top + HistoryGlobalMetrics.LabelHeight && b.Top < a.Top + HistoryGlobalMetrics.LabelHeight;
    }

    private sealed class EdgeSampler : IHistoryGlobalPathSink
    {
        private (double X, double Y) current;

        public List<(double X, double Y)> Points { get; } = [];

        public void MoveTo(double x, double y)
        {
            current = (x, y);
            Points.Add(current);
        }

        public void LineTo(double x, double y)
        {
            for (int step = 1; step <= CurveSamples; step++)
            {
                double t = (double)step / CurveSamples;
                Points.Add((current.X + ((x - current.X) * t), current.Y + ((y - current.Y) * t)));
            }

            current = (x, y);
        }

        public void CubicTo(double x1, double y1, double x2, double y2, double x3, double y3)
        {
            for (int step = 1; step <= CurveSamples; step++)
            {
                double t = (double)step / CurveSamples;
                double u = 1 - t;
                double x = (u * u * u * current.X) + (3 * u * u * t * x1) + (3 * u * t * t * x2) + (t * t * t * x3);
                double y = (u * u * u * current.Y) + (3 * u * u * t * y1) + (3 * u * t * t * y2) + (t * t * t * y3);
                Points.Add((x, y));
            }

            current = (x3, y3);
        }
    }
}
