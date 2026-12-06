using System.Windows;
using System.Windows.Media;

namespace cGitDiff.Tests.Support;

/// <summary>Works out how much a brush paints at a point from its own definition, for the brushes the app uses; any other brush fails loudly.</summary>
public static class BrushSampling
{
    private const double Opaque = 255;
    private const double Period = 2;

    /// <summary>The coverage, 0 to 1, of a brush at a point in the space the brush paints in.</summary>
    public static double AlphaAt(Brush? brush, Point point)
    {
        if (brush is null)
        {
            return 0;
        }

        if (brush.RelativeTransform is { } relative && !relative.Value.IsIdentity)
        {
            throw new NotSupportedException("A relative transform needs the bounds of the painted shape.");
        }

        Point inBrush = Inverse(brush.Transform?.Value ?? Matrix.Identity).Transform(point);

        return brush.Opacity * brush switch
        {
            SolidColorBrush solid => solid.Color.A / Opaque,
            LinearGradientBrush gradient => GradientAlpha(gradient, inBrush),
            DrawingBrush drawing => TileAlpha(drawing, inBrush),
            _ => throw new NotSupportedException($"A {brush.GetType().Name} cannot be read back."),
        };
    }

    private static Matrix Inverse(Matrix matrix)
    {
        matrix.Invert();
        return matrix;
    }

    private static double GradientAlpha(LinearGradientBrush gradient, Point point)
    {
        if (gradient.MappingMode != BrushMappingMode.Absolute)
        {
            throw new NotSupportedException("Only a gradient in absolute units can be read back.");
        }

        Vector axis = gradient.EndPoint - gradient.StartPoint;
        double along = ((point - gradient.StartPoint) * axis) / (axis * axis);
        double offset = gradient.SpreadMethod switch
        {
            GradientSpreadMethod.Pad => Math.Clamp(along, 0, 1),
            GradientSpreadMethod.Repeat => along - Math.Floor(along),
            _ => Reflected(along),
        };

        return StopAlpha(gradient.GradientStops.OrderBy(stop => stop.Offset).ToList(), offset);
    }

    private static double Reflected(double along)
    {
        double wrapped = along - (Period * Math.Floor(along / Period));
        return wrapped <= 1 ? wrapped : Period - wrapped;
    }

    // A stop at the offset itself belongs to the part after it, so the hard edge of a stripe is half open.
    private static double StopAlpha(List<GradientStop> stops, double offset)
    {
        int index = stops.FindLastIndex(stop => stop.Offset <= offset);

        if (index < 0)
        {
            return stops[0].Color.A / Opaque;
        }

        if (index == stops.Count - 1)
        {
            return stops[index].Color.A / Opaque;
        }

        GradientStop from = stops[index];
        GradientStop to = stops[index + 1];
        double share = (offset - from.Offset) / (to.Offset - from.Offset);
        return (from.Color.A + ((to.Color.A - from.Color.A) * share)) / Opaque;
    }

    private static double TileAlpha(DrawingBrush brush, Point point)
    {
        if (brush.TileMode != TileMode.Tile || brush.ViewportUnits != BrushMappingMode.Absolute || brush.ViewboxUnits != BrushMappingMode.Absolute)
        {
            throw new NotSupportedException("Only a tiled drawing in absolute units can be read back.");
        }

        Rect viewport = brush.Viewport;
        Rect viewbox = brush.Viewbox;
        double across = Wrapped(point.X - viewport.X, viewport.Width);
        double down = Wrapped(point.Y - viewport.Y, viewport.Height);
        var inDrawing = new Point(viewbox.X + (across * viewbox.Width / viewport.Width), viewbox.Y + (down * viewbox.Height / viewport.Height));
        return DrawingAlpha(brush.Drawing, inDrawing);
    }

    private static double Wrapped(double value, double size)
    {
        return value - (size * Math.Floor(value / size));
    }

    private static double DrawingAlpha(Drawing? drawing, Point point)
    {
        switch (drawing)
        {
            case null:
                return 0;
            case GeometryDrawing shape:
                return shape.Geometry.FillContains(point, 0, ToleranceType.Absolute) ? AlphaAt(shape.Brush, point) : 0;
            case DrawingGroup group:
                return GroupAlpha(group, point);
            default:
                throw new NotSupportedException($"A {drawing.GetType().Name} cannot be read back.");
        }
    }

    // Each child paints over the ones before it.
    private static double GroupAlpha(DrawingGroup group, Point point)
    {
        Point inGroup = Inverse(group.Transform?.Value ?? Matrix.Identity).Transform(point);
        double alpha = 0;

        foreach (Drawing child in group.Children)
        {
            double over = DrawingAlpha(child, inGroup);
            alpha = over + (alpha * (1 - over));
        }

        return alpha;
    }
}
