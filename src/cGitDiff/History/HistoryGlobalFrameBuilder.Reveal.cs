using System.Windows.Media;
using cGitDiff.Core.History;

namespace cGitDiff.History;

public sealed partial class HistoryGlobalFrameBuilder
{
    private const int WholeOverviewState = int.MaxValue;
    private const int MaxReplayChunks = 12;

    private readonly Dictionary<ChunkKey, ReplayChunk> replayChunks = [];
    private HistoryGlobalReplayPlan? replayPlan;
    private long replayClock;

    public int ReplayChunkCount => replayChunks.Count;

    /// <summary>How many drawables the chunk queries produced so far, so a test can show that a frame's work does not grow with the history.</summary>
    public long QueriedItemCount { get; private set; }

    /// <summary>How many rows the replay of the zoomed-out map counted so far, which for a growing reveal is the new rows and not the whole history.</summary>
    public long OverviewRowsTouched { get; private set; }

    /// <summary>Drops the drawings and ranks of the running replay, for a canvas that stops drawing.</summary>
    public void ReleaseReplay()
    {
        PrepareReplay(null);
    }

    /// <summary>Drops what belongs to one replay when another begins or none runs.</summary>
    private void PrepareReplay(HistoryGlobalReplayPlan? plan)
    {
        if (ReferenceEquals(plan, replayPlan))
        {
            return;
        }

        replayChunks.Clear();
        replayPlan = plan;
    }

    private void AddReplayVisual(HistoryGlobalLayout layout, HistoryGlobalLod lod, ChunkKey key, double pixelsPerDip, HistoryGlobalRevealFilter reveal, bool isVisible, List<DrawingVisual> visuals, ref int built)
    {
        if (!isVisible)
        {
            return;
        }

        ReplayChunk chunk = ReplayChunkOf(layout, lod, key, reveal.Plan!);
        chunk.LastUsed = ++replayClock;
        (int edges, int nodes) = chunk.StateAt(reveal);

        if (edges == 0)
        {
            chunk.Visual = null;
            return;
        }

        if (chunk.Visual is null || chunk.EdgeState != edges || chunk.NodeState != nodes)
        {
            chunk.Visual = RenderChunk(layout, lod, key, pixelsPerDip, reveal, chunk.Accumulator, layout.GetBounds());
            chunk.EdgeState = edges;
            chunk.NodeState = nodes;
            OverviewRowsTouched += chunk.Accumulator?.LastRowsTouched ?? 0;
            built++;
        }

        visuals.Add(chunk.Visual);
    }

    /// <summary>The ranks a chunk can show, read once per plan and layout picture, so a frame can tell a chunk that changed from one that did not.</summary>
    private ReplayChunk ReplayChunkOf(HistoryGlobalLayout layout, HistoryGlobalLod lod, ChunkKey key, HistoryGlobalReplayPlan plan)
    {
        long version = layout.HighlightVersion;

        if (replayChunks.TryGetValue(key, out ReplayChunk? known) && known.HighlightVersion == version)
        {
            return known;
        }

        var chunk = new ReplayChunk(version);
        (double left, double right) = lod.ChunkBounds(key.Index);

        if (lod.Mode == HistoryGlobalLodMode.Overview)
        {
            (chunk.MinRank, chunk.MaxRank) = layout.OverviewRankBounds(left, right, plan);
            chunk.Accumulator = new HistoryGlobalOverviewAccumulator();
        }
        else
        {
            layout.QueryDetailed(left - EdgePad, right + EdgePad, lod.ShowsLabels, HistoryGlobalRevealFilter.All, list);
            QueriedItemCount += list.DrawableCount;
            chunk.Ranks = RanksOf(plan, left, right);
        }

        replayChunks[key] = chunk;
        return chunk;
    }

    /// <summary>The sorted ranks of the rows that the nodes, edges and labels in the list belong to.</summary>
    private int[] RanksOf(HistoryGlobalReplayPlan plan, double left, double right)
    {
        var ranks = new List<int>(list.Nodes.Length + list.Edges.Length + list.Labels.Length);

        foreach (HistoryGlobalNodeDraw node in list.Nodes)
        {
            AddRank(ranks, plan.RankOf(node.Row));
        }

        foreach (HistoryGlobalEdgeDraw edge in list.Edges)
        {
            AddRank(ranks, plan.RankOf(edge.ChildRow));
        }

        foreach (HistoryGlobalLabelDraw label in list.Labels)
        {
            if (label.Left >= left && label.Left < right)
            {
                AddRank(ranks, plan.RankOf(label.Row));
            }
        }

        ranks.Sort();
        return Distinct(ranks);
    }

    private static void AddRank(List<int> ranks, int rank)
    {
        if (rank != HistoryGlobalReplayPlan.NotInPlan)
        {
            ranks.Add(rank);
        }
    }

    private static int[] Distinct(List<int> sorted)
    {
        int unique = 0;

        for (int i = 0; i < sorted.Count; i++)
        {
            if (i == 0 || sorted[i] != sorted[i - 1])
            {
                sorted[unique++] = sorted[i];
            }
        }

        sorted.RemoveRange(unique, sorted.Count - unique);
        return sorted.ToArray();
    }

    /// <summary>Keeps the counts of the zoomed-out chunks in view only, so the memory they hold follows the screen and not the history.</summary>
    private void EvictReplay(long frameStart)
    {
        while (replayChunks.Count > MaxReplayChunks)
        {
            ChunkKey oldest = replayChunks.MinBy(entry => entry.Value.LastUsed).Key;
            replayChunks.Remove(oldest);
        }

        foreach (ReplayChunk chunk in replayChunks.Values)
        {
            if (chunk.LastUsed <= frameStart && chunk.Accumulator is not null)
            {
                chunk.Accumulator = new HistoryGlobalOverviewAccumulator();
                chunk.Visual = null;
            }
        }
    }

    private static int CountBelow(int[] sortedRanks, int count)
    {
        int low = 0;
        int high = sortedRanks.Length;

        while (low < high)
        {
            int middle = (low + high) >>> 1;

            if (sortedRanks[middle] < count)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private sealed class ReplayChunk
    {
        public ReplayChunk(long highlightVersion)
        {
            HighlightVersion = highlightVersion;
        }

        public long HighlightVersion { get; }

        /// <summary>The sorted ranks of a detailed chunk, or null for an overview chunk, which keeps only the bounds.</summary>
        public int[]? Ranks { get; set; }

        public int MinRank { get; set; }

        public int MaxRank { get; set; }

        public DrawingVisual? Visual { get; set; }

        /// <summary>The counts of an overview chunk, which a growing reveal adds its new rows to, or null for a detailed chunk.</summary>
        public HistoryGlobalOverviewAccumulator? Accumulator { get; set; }

        public int EdgeState { get; set; }

        public int NodeState { get; set; }

        public long LastUsed { get; set; }

        /// <summary>How many of the chunk's rows the frame reveals, for edges and for nodes; the drawing only changes when one of the two does.</summary>
        public (int Edges, int Nodes) StateAt(HistoryGlobalRevealFilter reveal)
        {
            if (Ranks is { } ranks)
            {
                return (CountBelow(ranks, reveal.EdgeCount), CountBelow(ranks, reveal.NodeCount));
            }

            int edges = reveal.EdgeCount <= MinRank ? 0 : reveal.EdgeCount > MaxRank ? WholeOverviewState : reveal.EdgeCount;
            return (edges, edges);
        }
    }
}
