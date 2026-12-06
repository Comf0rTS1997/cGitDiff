using System.Windows;
using System.Windows.Media;

namespace cGitDiff.Tests.Support;

/// <summary>What a visual and everything under it drew, read from the recorded drawing instead of from pixels, so it needs no display and holds at any DPI.</summary>
public sealed class DrawingRecording
{
    private DrawingRecording(IReadOnlyList<RecordedShape> shapes)
    {
        Shapes = shapes;
    }

    /// <summary>Back to front, in the space of the recorded visual.</summary>
    public IReadOnlyList<RecordedShape> Shapes { get; }

    public IEnumerable<string> Signature => Shapes.Select(shape => shape.Signature);

    public static DrawingRecording Of(Visual root)
    {
        var shapes = new List<RecordedShape>();
        Collect(root, Matrix.Identity, shapes);
        return new DrawingRecording(shapes);
    }

    /// <summary>Like Of, but fails when the visual drew nothing at all, so a view that drew nothing cannot pass as drawn.</summary>
    public static DrawingRecording OfDrawn(Visual root)
    {
        DrawingRecording recording = Of(root);
        Assert.NotEmpty(recording.Shapes);
        return recording;
    }

    public IReadOnlyList<RecordedShape> PaintedWith(Brush brush)
    {
        return Shapes.Where(shape => shape.IsPaintedWith(brush)).ToList();
    }

    /// <summary>How much of the shapes drawn, text apart, cover a point, from 0 to 1, as one pixel there would show.</summary>
    public double CoverageAt(Point point)
    {
        double coverage = 0;

        foreach (RecordedShape shape in Shapes.Where(shape => !shape.IsText))
        {
            double over = shape.AlphaAt(point);
            coverage = over + (coverage * (1 - over));
        }

        return coverage;
    }

    private static void Collect(Visual visual, Matrix toRoot, List<RecordedShape> shapes)
    {
        CollectDrawing(VisualTreeHelper.GetDrawing(visual), toRoot, shapes);

        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(visual); index++)
        {
            if (VisualTreeHelper.GetChild(visual, index) is Visual child)
            {
                Collect(child, PlaceOf(child) * toRoot, shapes);
            }
        }
    }

    private static Matrix PlaceOf(Visual child)
    {
        Matrix place = VisualTreeHelper.GetTransform(child)?.Value ?? Matrix.Identity;
        Vector offset = VisualTreeHelper.GetOffset(child);
        place.Translate(offset.X, offset.Y);
        return place;
    }

    private static void CollectDrawing(Drawing? drawing, Matrix toRoot, List<RecordedShape> shapes)
    {
        switch (drawing)
        {
            case null:
                return;
            case DrawingGroup group:
                Matrix inGroup = group.Transform is null ? toRoot : group.Transform.Value * toRoot;

                foreach (Drawing child in group.Children)
                {
                    CollectDrawing(child, inGroup, shapes);
                }

                return;
            case GeometryDrawing shape:
                shapes.Add(RecordedShape.OfShape(shape, toRoot));
                return;
            case GlyphRunDrawing text:
                shapes.Add(RecordedShape.OfText(text, toRoot));
                return;
            default:
                throw new NotSupportedException($"A {drawing.GetType().Name} cannot be read back.");
        }
    }
}
