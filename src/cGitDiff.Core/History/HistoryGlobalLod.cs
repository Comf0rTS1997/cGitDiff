namespace cGitDiff.Core.History;

/// <summary>How much the map draws at a zoom: nodes, edges and labels; nodes and edges; or merged lane runs.</summary>
public enum HistoryGlobalLodMode
{
    Labels,
    Plain,
    Overview,
}

/// <summary>The level of detail for a zoom; drawings made for a level are only rescaled while the zoom stays inside it.</summary>
public readonly record struct HistoryGlobalLod(HistoryGlobalLodMode Mode, int Octave)
{
    private const double NominalZoomBase = 2;
    private const double MinNodeScreenRadius = 1.5;
    private const double EdgeScreenThickness = 2;
    private const double OverviewScreenThickness = 3;

    /// <summary>The zoom the drawings of this level are made for; the real zoom is between one and two times that.</summary>
    public double NominalZoom => Math.Pow(NominalZoomBase, Octave);

    /// <summary>The world width of one chunk, so a chunk covers the same number of screen pixels at its nominal zoom in every level.</summary>
    public double ChunkWorldWidth => HistoryGlobalMetrics.ChunkScreenPixels / NominalZoom;

    public double EdgeThickness => EdgeScreenThickness / NominalZoom;

    public double RunThickness => OverviewScreenThickness / NominalZoom;

    /// <summary>The world width of one cell of the overview, so a cell is a couple of pixels wide at the nominal zoom.</summary>
    public double OverviewBucketWidth => HistoryGlobalMetrics.OverviewBucketPixels / NominalZoom;

    /// <summary>Nodes keep their size until that would make them smaller than a pixel or two on screen.</summary>
    public double NodeRadius => Math.Max(HistoryGlobalMetrics.NodeRadius, MinNodeScreenRadius / NominalZoom);

    public bool ShowsLabels => Mode == HistoryGlobalLodMode.Labels;

    public static HistoryGlobalLod For(double zoom)
    {
        int octave = (int)Math.Floor(Math.Log2(zoom));

        if (zoom < HistoryGlobalMetrics.OverviewBelowZoom)
        {
            return new HistoryGlobalLod(HistoryGlobalLodMode.Overview, octave);
        }

        return new HistoryGlobalLod(zoom >= HistoryGlobalMetrics.LabelMinZoom ? HistoryGlobalLodMode.Labels : HistoryGlobalLodMode.Plain, octave);
    }

    public int ChunkIndexOf(double worldX)
    {
        return (int)Math.Floor(worldX / ChunkWorldWidth);
    }

    public (double Left, double Right) ChunkBounds(int index)
    {
        return (index * ChunkWorldWidth, (index + 1) * ChunkWorldWidth);
    }
}
