using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using cGitDiff.Core.History;

namespace cGitDiff.History;

/// <summary>Draws the Global map from cached chunk drawings under one transform, with input coalesced to one redraw per frame.</summary>
public sealed partial class HistoryGlobalCanvas : FrameworkElement
{
    public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
        nameof(Model),
        typeof(HistoryGlobalViewModel),
        typeof(HistoryGlobalCanvas),
        new PropertyMetadata(null, OnModelChanged));

    private const double SelectionRingGap = 3;
    private const double RingThickness = 2;
    private const double MinNodeScreenRadius = 3;
    private const double HoverNodeScale = 1.35;

    private readonly ContainerVisual world = new();
    private readonly ContainerVisual chunks = new();
    private readonly DrawingVisual overlay = new();
    private readonly MatrixTransform worldTransform = new();
    private readonly Stopwatch frameClock = Stopwatch.StartNew();

    private HistoryGlobalFrameBuilder? frames;
    private HistoryGlobalChunkRenderer? renderer;
    private HistoryGlobalPalette? palette;
    private bool isDirty = true;
    private bool isHooked;
    private bool isPrefetchQueued;
    private int hoverRow = HistoryGlobalViewModel.NoRow;

    public HistoryGlobalCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
        world.Transform = worldTransform;
        world.Children.Add(chunks);
        world.Children.Add(overlay);
        AddVisualChild(world);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public HistoryGlobalViewModel? Model
    {
        get => (HistoryGlobalViewModel?)GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index)
    {
        return world;
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters)
    {
        return new PointHitTestResult(this, hitTestParameters.HitPoint);
    }

    protected override AutomationPeer OnCreateAutomationPeer()
    {
        return new FrameworkElementAutomationPeer(this);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        Model?.Camera.SetViewport(sizeInfo.NewSize.Width, sizeInfo.NewSize.Height);
        Invalidate();
    }

    private static void OnModelChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((HistoryGlobalCanvas)sender).AttachModel(e.OldValue as HistoryGlobalViewModel, e.NewValue as HistoryGlobalViewModel);
    }

    private void AttachModel(HistoryGlobalViewModel? oldModel, HistoryGlobalViewModel? newModel)
    {
        if (isHooked)
        {
            Unsubscribe(oldModel);
            Subscribe(newModel);
        }

        if (newModel is not null && ActualWidth > 0)
        {
            newModel.Camera.SetViewport(ActualWidth, ActualHeight);
        }

        frames = null;
        renderer = null;
        ReleaseReveal();
        Invalidate();
    }

    private void Subscribe(HistoryGlobalViewModel? model)
    {
        if (model is null)
        {
            return;
        }

        model.LayoutChanged += OnModelChanged;
        model.SelectionChanged += OnModelChanged;
        model.CameraChanged += OnModelChanged;
    }

    private void Unsubscribe(HistoryGlobalViewModel? model)
    {
        if (model is null)
        {
            return;
        }

        model.LayoutChanged -= OnModelChanged;
        model.SelectionChanged -= OnModelChanged;
        model.CameraChanged -= OnModelChanged;
    }

    private void OnModelChanged(object? sender, EventArgs e)
    {
        Invalidate();
    }

    private void InvalidatePalette()
    {
        palette = null;
        frames = null;
        renderer = null;
        Invalidate();
    }

    private void Invalidate()
    {
        isDirty = true;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!isHooked)
        {
            isHooked = true;
            CompositionTarget.Rendering += OnRendering;
            Subscribe(Model);
        }

        Invalidate();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (isHooked)
        {
            isHooked = false;
            CompositionTarget.Rendering -= OnRendering;
            Unsubscribe(Model);
        }

        ReleaseReveal();
    }

    /// <summary>Draws the pending frame; the rendering loop calls this once per frame.</summary>
    public void RenderPending()
    {
        RenderPendingAt(frameClock.Elapsed);
    }

    /// <summary>Draws a frame whether or not anything changed, so tests can see the result without a window.</summary>
    public void RenderNow()
    {
        RenderAt(frameClock.Elapsed);
    }

    /// <summary>Draws the pending frame as of a frame time, which the rendering loop takes from the render tick and tests set directly.</summary>
    internal void RenderPendingAt(TimeSpan frameTime)
    {
        if (!isDirty && !IsRevealStale() && !pops.IsAnimating)
        {
            return;
        }

        RenderAt(frameTime);
    }

    internal void RenderAt(TimeSpan frameTime)
    {
        isDirty = false;
        RenderFrame(frameTime);
    }

    /// <summary>The number of chunk drawings currently attached.</summary>
    public int ChunkCount => chunks.Children.Count;

    private void OnRendering(object? sender, EventArgs e)
    {
        RenderPendingAt(e is RenderingEventArgs tick ? tick.RenderingTime : frameClock.Elapsed);
    }

    private void RenderFrame(TimeSpan frameTime)
    {
        if (Model?.Layout is not { } layout || ActualWidth <= 0 || ActualHeight <= 0)
        {
            chunks.Children.Clear();
            return;
        }

        EnsureFrames(Model);
        HistoryGlobalCamera camera = Model.Camera;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        drawnFilter = UpdateReveal(Model, camera, frameTime);
        HistoryGlobalFrame frame = frames!.Build(layout, camera, dpi, false, drawnFilter);
        SyncChunks(frame.Visuals);
        worldTransform.Matrix = new Matrix(camera.Zoom, 0, 0, camera.Zoom, camera.OffsetX, camera.OffsetY);
        DrawOverlay(layout, Model, frameTime);
        KeepAnimating();
        QueuePrefetch();
    }

    private void EnsureFrames(HistoryGlobalViewModel model)
    {
        if (frames is not null)
        {
            return;
        }

        palette = new HistoryGlobalPalette(CurrentBrushes());
        renderer = new HistoryGlobalChunkRenderer(palette, model.Text);
        frames = new HistoryGlobalFrameBuilder(renderer);
    }

    private void SyncChunks(IReadOnlyList<DrawingVisual> wanted)
    {
        for (int i = chunks.Children.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains((DrawingVisual)chunks.Children[i]))
            {
                chunks.Children.RemoveAt(i);
            }
        }

        foreach (DrawingVisual visual in wanted)
        {
            if (!chunks.Children.Contains(visual))
            {
                chunks.Children.Add(visual);
            }
        }
    }

    private void QueuePrefetch()
    {
        if (isPrefetchQueued || drawnFilter.IsActive)
        {
            return;
        }

        isPrefetchQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, PrefetchMargin);
    }

    private void PrefetchMargin()
    {
        isPrefetchQueued = false;

        if (Model?.Layout is { } layout && frames is not null && ActualWidth > 0 && !drawnFilter.IsActive)
        {
            frames.Build(layout, Model.Camera, VisualTreeHelper.GetDpi(this).PixelsPerDip, true);
        }
    }

    private void DrawOverlay(HistoryGlobalLayout layout, HistoryGlobalViewModel model, TimeSpan frameTime)
    {
        double pixel = 1 / model.Camera.Zoom;
        using DrawingContext context = overlay.RenderOpen();

        if (palette is null)
        {
            return;
        }

        if (model.Reveal is { } reveal)
        {
            DrawReplayOverlay(context, layout, model.Camera, reveal, frameTime);
            return;
        }

        DrawRing(context, layout, model.SelectedRow, palette.Selection, pixel, RingThickness);
        DrawRing(context, layout, model.ComparedRow, palette.Comparison, pixel, RingThickness);

        DrawHoveredNode(context, layout, model.Camera);
    }

    private void DrawHoveredNode(DrawingContext context, HistoryGlobalLayout layout, HistoryGlobalCamera camera)
    {
        HistoryGlobalLod lod = HistoryGlobalLod.For(camera.Zoom);

        if (hoverRow < 0 || renderer is null || lod.Mode == HistoryGlobalLodMode.Overview || !drawnFilter.ShowsNode(hoverRow) || !layout.TryGetPosition(hoverRow, out double x, out double y))
        {
            return;
        }

        if (layout.Describe(hoverRow) is { } info)
        {
            renderer.DrawNode(context, info.Class, info.IsHead, x, y, lod.NodeRadius * HoverNodeScale, lod);
        }
    }

    private static void DrawRing(DrawingContext context, HistoryGlobalLayout layout, int row, Brush brush, double pixel, double thickness)
    {
        if (row < 0 || !layout.TryGetPosition(row, out double x, out double y))
        {
            return;
        }

        double radius = Math.Max(HistoryGlobalMetrics.NodeRadius, MinNodeScreenRadius * pixel) + (SelectionRingGap * pixel);
        var pen = new Pen(brush, thickness * pixel);
        pen.Freeze();
        context.DrawEllipse(null, pen, new Point(x, y), radius, radius);
    }

    private void SetHover(int row)
    {
        if (row != hoverRow)
        {
            hoverRow = row;
            Invalidate();
        }
    }
}
