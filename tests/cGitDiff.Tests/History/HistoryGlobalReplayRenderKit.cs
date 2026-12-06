using System.Collections.Immutable;
using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.Support;

namespace cGitDiff.Tests.History;

/// <summary>Layouts, plans and recordings for the tests of the replay drawing, so each test reads as one claim.</summary>
public static class HistoryGlobalReplayRenderKit
{
    public const double ViewportWidth = 1920;
    public const double ViewportHeight = 1080;
    public const double NarrowWidth = 500;
    public const double NarrowHeight = 400;
    public const double Dpi = 1;
    public const double ScaledDpi = 1.25;
    public const double PlainZoom = 0.3;
    public const double OverviewZoom = 0.02;
    public const double EdgePad = HistoryGlobalMetrics.ColumnWidth * 2;
    private const int SideBranchSeed = 5;
    private const int BranchEvery = 7;
    private const int BatchSize = 500;
    private const long BaseTime = 1_700_000_000;
    private const string Person = "Test User";
    private const string Email = "test@example.com";

    public static HistoryGlobalFrameBuilder NewBuilder()
    {
        return new HistoryGlobalFrameBuilder(new HistoryGlobalChunkRenderer(HistoryGlobalTestPalette.Create(), new HistoryGlobalGlyphText(11)));
    }

    public static HistoryGlobalLayout SyntheticLayout(int mainCommits)
    {
        (IReadOnlyList<HistoryCommitHeader> headers, IReadOnlyList<GitObjectId> tips) = HistoryGlobalTestKit.Synthetic(mainCommits, SideBranchSeed, BranchEvery);
        HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOfSynthetic(headers, tips));
        HistoryGlobalTestKit.AppendInBatches(layout, headers, BatchSize);
        return layout;
    }

    public static HistoryGlobalLayout LayoutOf(IReadOnlyList<HistoryCommitHeader> headers)
    {
        HistoryGlobalLayout layout = HistoryGlobalTestKit.NewLayout(HistoryGlobalTestKit.RefsOf(headers[0].Id, headers[0].Id));
        HistoryGlobalTestKit.AppendInBatches(layout, headers, BatchSize);
        return layout;
    }

    /// <summary>Two branches whose commit times alternate, so the rows of one chunk hold every second rank of the plan.</summary>
    public static IReadOnlyList<HistoryCommitHeader> InterleavedHistory(int branchLength)
    {
        var headers = new List<HistoryCommitHeader> { Header("merge", ["a0", "b0"], BaseTime + 1) };

        foreach (string branch in new[] { "a", "b" })
        {
            int offset = branch == "a" ? 0 : 1;

            for (int i = 0; i < branchLength; i++)
            {
                string parent = i + 1 < branchLength ? $"{branch}{i + 1}" : "root";
                headers.Add(Header($"{branch}{i}", [parent], BaseTime - (2 * i) - offset));
            }
        }

        headers.Add(Header("root", [], BaseTime - (2 * branchLength) - 2));
        return headers;
    }

    /// <summary>A merge whose second parent is a side commit that forks from the root, so one edge runs the whole length of the map.</summary>
    public static IReadOnlyList<HistoryCommitHeader> LongEdgeHistory(int chainLength)
    {
        var graph = new HistoryTestGraph().Add("merge", "c2", "side").Add("side", "root");

        for (int i = 2; i < chainLength; i++)
        {
            graph.Add($"c{i}", i + 1 < chainLength ? $"c{i + 1}" : "root");
        }

        return graph.Add("root").Commits;
    }

    public static HistoryGlobalReplayPlan PlanOf(HistoryGlobalLayout layout)
    {
        return HistoryGlobalReplayPlan.Build(layout, CancellationToken.None);
    }

    public static HistoryGlobalCamera CameraOver(HistoryGlobalLayout layout, double width, double height)
    {
        var camera = new HistoryGlobalCamera();
        camera.SetViewport(width, height);
        camera.SetBounds(layout.GetBounds());
        return camera;
    }

    /// <summary>The camera of a view that shows exactly the one chunk of a zoom level with the given index.</summary>
    public static HistoryGlobalCamera CameraOnChunk(HistoryGlobalLayout layout, double zoom, int chunkIndex)
    {
        HistoryGlobalCamera camera = CameraOver(layout, NarrowWidth, NarrowHeight);
        HistoryGlobalLod lod = HistoryGlobalLod.For(zoom);
        (double left, double right) = lod.ChunkBounds(chunkIndex);
        camera.CenterOn((left + right) / 2, layout.GetBounds().Height / 2, zoom);
        return camera;
    }

    public static HistoryGlobalRevealFilter Showing(HistoryGlobalReplayPlan plan, int count)
    {
        return HistoryGlobalRevealFilter.Of(new HistoryGlobalReveal(plan, count));
    }

    /// <summary>Everything the frame's visuals drew, read back from the recorded drawing.</summary>
    public static DrawingRecording Record(HistoryGlobalFrame frame)
    {
        var root = new ContainerVisual();

        foreach (DrawingVisual visual in frame.Visuals)
        {
            root.Children.Add(visual);
        }

        DrawingRecording recording = DrawingRecording.Of(root);
        root.Children.Clear();
        return recording;
    }

    /// <summary>The shapes with no fill, which are the edges and the lane runs.</summary>
    public static IEnumerable<RecordedShape> LineShapes(DrawingRecording recording)
    {
        return recording.Shapes.Where(shape => !shape.IsText && shape.Brush is null);
    }

    public static Rect LineExtent(DrawingRecording recording)
    {
        Rect extent = Rect.Empty;

        foreach (RecordedShape shape in LineShapes(recording))
        {
            extent.Union(shape.Bounds);
        }

        return extent;
    }

    public static int TextCount(DrawingRecording recording)
    {
        return recording.Shapes.Count(shape => shape.IsText);
    }

    public static bool DrawsNodeAt(DrawingRecording recording, HistoryGlobalLayout layout, int row)
    {
        layout.TryGetPosition(row, out double x, out double y);
        return recording.CoverageAt(new Point(x, y)) > 0;
    }

    /// <summary>The rows whose nodes lie well inside a camera's view, so a chunk edge never hides one from the check.</summary>
    public static IEnumerable<int> RowsInView(HistoryGlobalLayout layout, HistoryGlobalCamera camera)
    {
        double inset = HistoryGlobalMetrics.ColumnWidth;

        for (int row = 0; row < layout.RowCount; row++)
        {
            if (layout.TryGetPosition(row, out double x, out _) && x > camera.WorldLeft + inset && x < camera.WorldRight - inset)
            {
                yield return row;
            }
        }
    }

    private static HistoryCommitHeader Header(string name, string[] parents, long time)
    {
        ImmutableArray<GitObjectId> parentIds = [.. parents.Select(HistoryTestGraph.IdOf)];
        return new HistoryCommitHeader(HistoryTestGraph.IdOf(name), parentIds, Person, Email, Person, Email, time, time, name);
    }

    public static int[] RanksIn(HistoryGlobalLayout layout, HistoryGlobalReplayPlan plan, double left, double right, bool withLabels)
    {
        var list = new HistoryGlobalDrawList();
        layout.QueryDetailed(left - EdgePad, right + EdgePad, withLabels, list);
        var ranks = new SortedSet<int>();

        foreach (HistoryGlobalNodeDraw node in list.Nodes)
        {
            ranks.Add(plan.RankOf(node.Row));
        }

        foreach (HistoryGlobalEdgeDraw edge in list.Edges)
        {
            ranks.Add(plan.RankOf(edge.ChildRow));
        }

        foreach (HistoryGlobalLabelDraw label in list.Labels)
        {
            if (label.Left >= left && label.Left < right)
            {
                ranks.Add(plan.RankOf(label.Row));
            }
        }

        ranks.Remove(HistoryGlobalReplayPlan.NotInPlan);
        return [.. ranks];
    }
}
