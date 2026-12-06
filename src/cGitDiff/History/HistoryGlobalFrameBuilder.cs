using System.Windows;
using System.Windows.Media;
using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>The chunks to show for one camera, and how many of them had to be drawn for it.</summary>
public sealed record HistoryGlobalFrame(IReadOnlyList<DrawingVisual> Visuals, int BuiltCount);

/// <summary>Keeps the drawn chunks of the map and draws again only the ones a pan, a level change or a new highlight made stale.</summary>
public sealed partial class HistoryGlobalFrameBuilder
{
    public const int MaxCachedChunks = 48;
    private const int MarginChunks = 1;
    private const double EdgePad = HistoryGlobalMetrics.ColumnWidth * 2;
    private const double VerticalPad = HistoryGlobalMetrics.Padding;

    private readonly HistoryGlobalChunkRenderer renderer;
    private readonly Dictionary<ChunkKey, CachedChunk> cache = [];
    private readonly HistoryGlobalDrawList list = new();
    private HistoryGlobalLayout? cachedLayout;
    private double cachedDpi;
    private long clock;

    public HistoryGlobalFrameBuilder(HistoryGlobalChunkRenderer renderer)
    {
        this.renderer = renderer;
    }

    public int CachedCount => cache.Count;

    /// <summary>Draws the chunks the camera sees that are missing or stale; with margin set, the neighbours of the view too.</summary>
    public HistoryGlobalFrame Build(HistoryGlobalLayout layout, HistoryGlobalCamera camera, double pixelsPerDip, bool includeMargin)
    {
        return Build(layout, camera, pixelsPerDip, includeMargin, HistoryGlobalRevealFilter.All);
    }

    /// <summary>Like the plain build, but while a replay runs it draws only what the filter reveals, and the margin is left to the idle time of the next pan.</summary>
    public HistoryGlobalFrame Build(HistoryGlobalLayout layout, HistoryGlobalCamera camera, double pixelsPerDip, bool includeMargin, HistoryGlobalRevealFilter reveal)
    {
        DropChunksOfOtherSources(layout, pixelsPerDip);
        bool isReplay = reveal.IsActive && layout.IsComplete;
        PrepareReplay(isReplay ? reveal.Plan : null);
        long frameStart = replayClock;
        HistoryGlobalLod lod = HistoryGlobalLod.For(camera.Zoom);
        int margin = includeMargin ? MarginChunks : 0;
        int first = lod.ChunkIndexOf(camera.WorldLeft) - margin;
        int last = lod.ChunkIndexOf(camera.WorldRight) + margin;
        int visibleFirst = first + margin;
        int visibleLast = last - margin;
        var visuals = new List<DrawingVisual>(last - first + 1);
        int built = 0;

        for (int index = first; index <= last; index++)
        {
            bool isVisible = index >= visibleFirst && index <= visibleLast;
            ChunkKey key = new(lod.Mode, lod.Octave, index);

            if (isReplay)
            {
                AddReplayVisual(layout, lod, key, pixelsPerDip, reveal, isVisible, visuals, ref built);
                continue;
            }

            if (!TryGetFresh(layout, key, lod, out CachedChunk? chunk))
            {
                chunk = Draw(layout, lod, key, pixelsPerDip);
                built++;
            }

            chunk.LastUsed = ++clock;

            if (isVisible)
            {
                visuals.Add(chunk.Visual);
            }
        }

        Evict();
        EvictReplay(frameStart);
        return new HistoryGlobalFrame(visuals, built);
    }

    public void Clear()
    {
        cache.Clear();
        replayChunks.Clear();
        replayPlan = null;
        cachedLayout = null;
    }

    /// <summary>Drawings belong to one layout and one scale of the screen; a reload or a change of DPI makes every cached chunk wrong.</summary>
    private void DropChunksOfOtherSources(HistoryGlobalLayout layout, double pixelsPerDip)
    {
        if (ReferenceEquals(layout, cachedLayout) && pixelsPerDip == cachedDpi)
        {
            return;
        }

        cache.Clear();
        replayChunks.Clear();
        cachedLayout = layout;
        cachedDpi = pixelsPerDip;
    }

    private bool TryGetFresh(HistoryGlobalLayout layout, ChunkKey key, HistoryGlobalLod lod, out CachedChunk chunk)
    {
        if (!cache.TryGetValue(key, out CachedChunk? found))
        {
            chunk = null!;
            return false;
        }

        chunk = found;
        return !IsStale(layout, found, lod, key.Index);
    }

    private static bool IsStale(HistoryGlobalLayout layout, CachedChunk chunk, HistoryGlobalLod lod, int index)
    {
        if (chunk.HighlightVersion != layout.HighlightVersion)
        {
            return true;
        }

        if (chunk.WasComplete)
        {
            return false;
        }

        if (layout.IsComplete)
        {
            return true;
        }

        (double left, _) = lod.ChunkBounds(index);
        return chunk.Rows != layout.RowCount && chunk.Frontier > left - EdgePad;
    }

    private CachedChunk Draw(HistoryGlobalLayout layout, HistoryGlobalLod lod, ChunkKey key, double pixelsPerDip)
    {
        HistoryGlobalBounds bounds = layout.GetBounds();
        long highlightVersion = layout.HighlightVersion;
        bool complete = layout.IsComplete;
        DrawingVisual visual = RenderChunk(layout, lod, key, pixelsPerDip, HistoryGlobalRevealFilter.All, null, bounds);
        var chunk = new CachedChunk(visual, highlightVersion, layout.RowCount, bounds.Left, complete);
        cache[key] = chunk;
        return chunk;
    }

    private DrawingVisual RenderChunk(HistoryGlobalLayout layout, HistoryGlobalLod lod, ChunkKey key, double pixelsPerDip, HistoryGlobalRevealFilter reveal, HistoryGlobalOverviewAccumulator? accumulator, HistoryGlobalBounds bounds)
    {
        (double left, double right) = lod.ChunkBounds(key.Index);
        Query(layout, lod, left, right, reveal, accumulator);
        QueriedItemCount += list.DrawableCount;
        var rect = new Rect(left, bounds.Top - VerticalPad, right - left, bounds.Height + (2 * VerticalPad));
        DrawingGroup drawing = renderer.Render(list, lod, rect, pixelsPerDip);
        var visual = new DrawingVisual();

        using (DrawingContext context = visual.RenderOpen())
        {
            context.DrawDrawing(drawing);
        }

        return visual;
    }

    private void Query(HistoryGlobalLayout layout, HistoryGlobalLod lod, double left, double right, HistoryGlobalRevealFilter reveal, HistoryGlobalOverviewAccumulator? accumulator)
    {
        if (lod.Mode == HistoryGlobalLodMode.Overview && accumulator is not null)
        {
            layout.QueryOverview(left, right, lod.OverviewBucketWidth, reveal, accumulator, list);
            return;
        }

        if (lod.Mode == HistoryGlobalLodMode.Overview)
        {
            layout.QueryOverview(left, right, lod.OverviewBucketWidth, list);
            return;
        }

        layout.QueryDetailed(left - EdgePad, right + EdgePad, lod.ShowsLabels, reveal, list);
    }

    private void Evict()
    {
        while (cache.Count > MaxCachedChunks)
        {
            ChunkKey oldest = cache.MinBy(entry => entry.Value.LastUsed).Key;
            cache.Remove(oldest);
        }
    }

    private readonly record struct ChunkKey(HistoryGlobalLodMode Mode, int Octave, int Index);

    private sealed class CachedChunk
    {
        public CachedChunk(DrawingVisual visual, long highlightVersion, int rows, double frontier, bool wasComplete)
        {
            Visual = visual;
            HighlightVersion = highlightVersion;
            Rows = rows;
            Frontier = frontier;
            WasComplete = wasComplete;
        }

        public DrawingVisual Visual { get; }

        public long HighlightVersion { get; }

        public int Rows { get; }

        public double Frontier { get; }

        public bool WasComplete { get; }

        public long LastUsed { get; set; }
    }
}
