using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace cGitDiff.Tests.Support;

/// <summary>One shape or run of text a visual drew, read back from its recorded drawing and placed in the space of the visual that was recorded.</summary>
public sealed class RecordedShape
{
    private readonly Geometry geometry;
    private readonly Matrix fromRoot;

    private RecordedShape(Geometry geometry, Brush? brush, Matrix toRoot, bool isText, Rect bounds)
    {
        this.geometry = geometry;
        IsText = isText;
        Brush = brush;
        Bounds = new MatrixTransform(toRoot).TransformBounds(bounds);
        fromRoot = toRoot;
        fromRoot.Invert();
    }

    public Brush? Brush { get; }

    public Rect Bounds { get; }

    public bool IsText { get; }

    public Type GeometryType => geometry.GetType();

    /// <summary>The shape, its place and its brush as one string, so two recordings can be compared whole.</summary>
    public string Signature => string.Create(CultureInfo.InvariantCulture, $"{(IsText ? "text" : "shape")} {Bounds} {Describe(Brush)}");

    public static RecordedShape OfShape(GeometryDrawing drawing, Matrix toRoot)
    {
        return new RecordedShape(drawing.Geometry, drawing.Brush, toRoot, false, drawing.Geometry.Bounds);
    }

    public static RecordedShape OfText(GlyphRunDrawing drawing, Matrix toRoot)
    {
        Point baseline = drawing.GlyphRun.BaselineOrigin;
        Rect ink = drawing.GlyphRun.ComputeInkBoundingBox();

        // A run of blanks has no ink, so it is kept as a point at its baseline.
        if (ink.IsEmpty)
        {
            ink = new Rect(baseline, new Size(0, 0));
        }
        else
        {
            ink.Offset(baseline.X, baseline.Y);
        }

        return new RecordedShape(new RectangleGeometry(ink), drawing.ForegroundBrush, toRoot, true, ink);
    }

    /// <summary>Whether a point of the recorded visual lies inside the shape, curves and rounded corners included.</summary>
    public bool Contains(Point point)
    {
        return geometry.FillContains(fromRoot.Transform(point), 0, ToleranceType.Absolute);
    }

    /// <summary>How much of the pixel colour the shape would paint at a point, from 0 to 1, as its brush lays out.</summary>
    public double AlphaAt(Point point)
    {
        Point local = fromRoot.Transform(point);
        return geometry.FillContains(local, 0, ToleranceType.Absolute) ? BrushSampling.AlphaAt(Brush, local) : 0;
    }

    public bool IsPaintedWith(Brush other)
    {
        return Brush is not null && (ReferenceEquals(Brush, other) || Brush.Equals(other));
    }

    private static string Describe(Brush? brush)
    {
        return brush switch
        {
            null => "none",
            SolidColorBrush solid => string.Create(CultureInfo.InvariantCulture, $"{solid.Color}*{solid.Opacity}"),
            _ => brush.GetType().Name,
        };
    }
}
