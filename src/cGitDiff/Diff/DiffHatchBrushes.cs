using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;

namespace cGitDiff.Diff;

/// <summary>Makes the stripe brushes of the diff from the theme's filler colour: diagonal stripes for the empty side of a split row and thin vertical lines for collapsed unchanged lines.</summary>
public static class DiffHatchBrushes
{
    private const double DiagonalPeriod = 10;
    private const double DiagonalAngle = 45;
    private const double VerticalPeriod = 6;
    private const double VerticalLine = 1;
    private const double HalfPeriod = 0.5;

    private static readonly ConcurrentDictionary<Color, Brush> Diagonals = new();
    private static readonly ConcurrentDictionary<Color, Brush> Verticals = new();

    /// <summary>Stripes of 5 on and 5 off that rise to the right, half the row covered.</summary>
    public static Brush For(Brush filler)
    {
        return filler is SolidColorBrush solid ? Diagonals.GetOrAdd(solid.Color, color => CreateDiagonal(color)) : filler;
    }

    /// <summary>One line of 1 in every 6, straight up and down.</summary>
    public static Brush ForGap(Brush filler)
    {
        return filler is SolidColorBrush solid ? Verticals.GetOrAdd(solid.Color, color => CreateVertical(color)) : filler;
    }

    private static Brush CreateDiagonal(Color color)
    {
        LinearGradientBrush brush = Stripes(color);
        brush.Transform = new RotateTransform(DiagonalAngle);
        brush.Freeze();
        return brush;
    }

    // A tile of one covered column and the rest empty, so the lines stay one device pixel wide instead of blurring like a gradient edge.
    private static Brush CreateVertical(Color color)
    {
        var line = new GeometryDrawing(new SolidColorBrush(color), null, new RectangleGeometry(new Rect(0, 0, VerticalLine, VerticalPeriod)));
        var empty = new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, VerticalPeriod, VerticalPeriod)));
        var brush = new DrawingBrush(new DrawingGroup { Children = { empty, line } })
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, VerticalPeriod, VerticalPeriod),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, VerticalPeriod, VerticalPeriod),
            ViewboxUnits = BrushMappingMode.Absolute,
        };

        brush.Freeze();
        return brush;
    }

    // A repeating gradient with hard edges: the colour for the first half of each period, then nothing.
    private static LinearGradientBrush Stripes(Color color)
    {
        return new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(0, 0),
            EndPoint = new Point(DiagonalPeriod, 0),
            SpreadMethod = GradientSpreadMethod.Repeat,
            GradientStops =
            [
                new GradientStop(color, 0),
                new GradientStop(color, HalfPeriod),
                new GradientStop(Colors.Transparent, HalfPeriod),
                new GradientStop(Colors.Transparent, 1),
            ],
        };
    }
}
