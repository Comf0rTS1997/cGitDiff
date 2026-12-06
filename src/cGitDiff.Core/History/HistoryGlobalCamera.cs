namespace cGitDiff.Core.History;

/// <summary>Where the map sits in the window: the zoom and the world point in the middle, as pure math.</summary>
public sealed class HistoryGlobalCamera
{
    private const double Half = 2;

    private double zoom = 1;
    private double centerX;
    private double centerY;
    private double viewWidth;
    private double viewHeight;
    private double fitZoom = 1;
    private HistoryGlobalBounds bounds;

    /// <summary>Raised after any change of zoom, position or viewport.</summary>
    public event EventHandler? Changed;

    public double Zoom => zoom;

    public double OffsetX => (viewWidth / Half) - (centerX * zoom);

    public double OffsetY => (viewHeight / Half) - (centerY * zoom);

    public double ViewWidth => viewWidth;

    public double ViewHeight => viewHeight;

    /// <summary>True while the camera follows the largest zoom that shows the whole map.</summary>
    public bool IsFit { get; private set; }

    /// <summary>The zoom that shows the whole map, which on a huge repository is far below the usual minimum.</summary>
    public double FitZoom => fitZoom;

    /// <summary>The lowest zoom a user can reach: the usual minimum, or the fit zoom when the map is too large for it.</summary>
    public double MinZoom => Math.Min(HistoryGlobalMetrics.ZoomMin, fitZoom);

    public double WorldLeft => WorldX(0);

    public double WorldRight => WorldX(viewWidth);

    public double WorldTop => WorldY(0);

    public double WorldBottom => WorldY(viewHeight);

    public double ScreenX(double worldX)
    {
        return (worldX * zoom) + OffsetX;
    }

    public double ScreenY(double worldY)
    {
        return (worldY * zoom) + OffsetY;
    }

    public double WorldX(double screenX)
    {
        return (screenX - OffsetX) / zoom;
    }

    public double WorldY(double screenY)
    {
        return (screenY - OffsetY) / zoom;
    }

    /// <summary>Sets the window size and, while in fit mode, fits the map again; otherwise the centre stays.</summary>
    public void SetViewport(double width, double height)
    {
        viewWidth = width;
        viewHeight = height;
        RecomputeFit();

        if (IsFit)
        {
            ApplyFit();
        }

        RaiseChanged();
    }

    /// <summary>Tells the camera how big the map is; a growing map moves the fit zoom, and in fit mode the picture follows.</summary>
    public void SetBounds(HistoryGlobalBounds mapBounds)
    {
        bounds = mapBounds;
        RecomputeFit();

        if (IsFit)
        {
            ApplyFit();
            RaiseChanged();
        }
    }

    /// <summary>Zooms so the world point under the anchor stays under it, within the allowed range.</summary>
    public void ZoomAt(double newZoom, double anchorX, double anchorY)
    {
        double clamped = Math.Clamp(newZoom, MinZoom, HistoryGlobalMetrics.ZoomMax);

        if (clamped == zoom)
        {
            return;
        }

        double worldX = WorldX(anchorX);
        double worldY = WorldY(anchorY);
        zoom = clamped;
        centerX = worldX - ((anchorX - (viewWidth / Half)) / zoom);
        centerY = worldY - ((anchorY - (viewHeight / Half)) / zoom);
        IsFit = false;
        RaiseChanged();
    }

    public void ZoomBy(double factor, double anchorX, double anchorY)
    {
        ZoomAt(zoom * factor, anchorX, anchorY);
    }

    /// <summary>One zoom step about the middle of the window, as the plus and minus buttons do.</summary>
    public void ZoomStep(bool zoomIn)
    {
        double factor = zoomIn ? HistoryGlobalMetrics.ZoomStep : 1 / HistoryGlobalMetrics.ZoomStep;
        ZoomBy(factor, viewWidth / Half, viewHeight / Half);
    }

    public void PanBy(double screenDx, double screenDy)
    {
        if (screenDx == 0 && screenDy == 0)
        {
            return;
        }

        centerX -= screenDx / zoom;
        centerY -= screenDy / zoom;
        IsFit = false;
        RaiseChanged();
    }

    /// <summary>Moves the map so a world point sits in the middle of the window.</summary>
    public void CenterOn(double worldX, double worldY)
    {
        centerX = worldX;
        centerY = worldY;
        IsFit = false;
        RaiseChanged();
    }

    /// <summary>Centres on a world point at the given zoom, as when the map opens at 100 % on HEAD.</summary>
    public void CenterOn(double worldX, double worldY, double newZoom)
    {
        zoom = Math.Clamp(newZoom, MinZoom, HistoryGlobalMetrics.ZoomMax);
        CenterOn(worldX, worldY);
    }

    /// <summary>Shows the whole map and keeps showing it when the window or the map changes.</summary>
    public void Fit()
    {
        IsFit = true;
        RecomputeFit();
        ApplyFit();
        RaiseChanged();
    }

    private void RecomputeFit()
    {
        if (viewWidth <= 0 || viewHeight <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
        {
            fitZoom = 1;
            return;
        }

        double fit = Math.Min(viewWidth / bounds.Width, viewHeight / bounds.Height);
        fitZoom = Math.Clamp(fit, HistoryGlobalMetrics.FitZoomFloor, HistoryGlobalMetrics.FitZoomMax);
    }

    private void ApplyFit()
    {
        zoom = fitZoom;
        centerX = bounds.Left + (bounds.Width / Half);
        centerY = bounds.Top + (bounds.Height / Half);
    }

    private void RaiseChanged()
    {
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
