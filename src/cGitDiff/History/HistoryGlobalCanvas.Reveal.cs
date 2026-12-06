using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.History;
using cGitDiff.Themes;

namespace cGitDiff.History;

public sealed partial class HistoryGlobalCanvas
{
    private const double PopRingGrowPixels = 14;
    private const double PopRingThickness = 2;
    private const double MinVisiblePopScale = 0.01;

    private readonly HistoryGlobalRevealPops pops = new();
    private readonly List<HistoryGlobalRevealPop> activePops = [];
    private HistoryGlobalReveal? drawnReveal;
    private HistoryGlobalRevealFilter drawnFilter;

    /// <summary>The number of nodes that are popping in right now.</summary>
    internal int PopCount => activePops.Count;

    private bool IsRevealStale()
    {
        return Model is { } model && model.Reveal != drawnReveal;
    }

    private HistoryGlobalRevealFilter UpdateReveal(HistoryGlobalViewModel model, HistoryGlobalCamera camera, TimeSpan frameTime)
    {
        HistoryGlobalReveal? reveal = model.Reveal;
        drawnReveal = reveal;
        pops.Update(reveal, frameTime, MotionScope.GetAnimationsOn(this));

        if (reveal is not { } current)
        {
            activePops.Clear();
            return HistoryGlobalRevealFilter.All;
        }

        bool hasNodes = HistoryGlobalLod.For(camera.Zoom).Mode != HistoryGlobalLodMode.Overview;
        return new HistoryGlobalRevealFilter(current.Plan, current.Count, hasNodes ? pops.SettledCount(current) : current.Count);
    }

    /// <summary>Lets go of the plan and the replay drawings, so a canvas that stops drawing keeps nothing of a replay that ended.</summary>
    private void ReleaseReveal()
    {
        pops.Update(null, TimeSpan.Zero, false);
        activePops.Clear();
        drawnReveal = null;
        drawnFilter = HistoryGlobalRevealFilter.All;
        frames?.ReleaseReplay();
    }

    private void KeepAnimating()
    {
        if (pops.IsAnimating)
        {
            Invalidate();
        }
    }

    /// <summary>A replay hides the selection and the comparison, so only the popping nodes and the hovered node are drawn on top of the chunks.</summary>
    private void DrawReplayOverlay(DrawingContext context, HistoryGlobalLayout layout, HistoryGlobalCamera camera, HistoryGlobalReveal reveal, TimeSpan frameTime)
    {
        DrawPops(context, layout, camera, reveal, frameTime);
        DrawHoveredNode(context, layout, camera);
    }

    private void DrawPops(DrawingContext context, HistoryGlobalLayout layout, HistoryGlobalCamera camera, HistoryGlobalReveal reveal, TimeSpan frameTime)
    {
        HistoryGlobalLod lod = HistoryGlobalLod.For(camera.Zoom);
        pops.CopyActive(frameTime, activePops);

        if (renderer is null || lod.Mode == HistoryGlobalLodMode.Overview)
        {
            return;
        }

        foreach (HistoryGlobalRevealPop pop in activePops)
        {
            int row = reveal.Plan.RowAt(pop.Rank);

            if (layout.TryGetNodeLook(row, out double x, out double y, out HistoryGlobalNodeClass nodeClass, out bool isHead))
            {
                DrawPop(context, renderer, lod, camera, pop, new PopNode(x, y, nodeClass, isHead));
            }
        }
    }

    private static void DrawPop(DrawingContext context, HistoryGlobalChunkRenderer renderer, HistoryGlobalLod lod, HistoryGlobalCamera camera, HistoryGlobalRevealPop pop, PopNode node)
    {
        double scale = HistoryGlobalRevealPops.ScaleAt(pop.Progress);

        if (scale > MinVisiblePopScale)
        {
            renderer.DrawScaledNode(context, node.Class, node.IsHead, node.X, node.Y, scale, lod);
        }

        double pixel = 1 / camera.Zoom;
        double ringRadius = lod.NodeRadius + (PopRingGrowPixels * pixel * pop.Progress);
        context.PushOpacity(1 - pop.Progress);
        context.DrawEllipse(null, renderer.RingPen(node.Class, PopRingThickness * pixel), new Point(node.X, node.Y), ringRadius, ringRadius);
        context.Pop();
    }

    private readonly record struct PopNode(double X, double Y, HistoryGlobalNodeClass Class, bool IsHead);
}
