using System.Globalization;
using System.Windows;
using System.Windows.Media;
using cGitDiff.Tests.App;

namespace cGitDiff.Tests.Support;

/// <summary>The recording helper the look tests rely on: it reads drawings back and refuses a visual that drew nothing.</summary>
[Collection(WpfCollection.Name)]
public sealed class DrawingRecordingTests
{
    private const double Tolerance = 0.01;
    private const double FontSize = 12;
    private static readonly Rect Square = new(2, 3, 10, 10);

    private readonly WpfAppFixture wpf;

    public DrawingRecordingTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    [Fact]
    public Task OfDrawn_returns_the_shapes_a_visual_drew_and_where() => wpf.RunAsync(() =>
    {
        var visual = new DrawingVisual();
        using (DrawingContext context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.Red, null, Square);
        }

        RecordedShape shape = Assert.Single(DrawingRecording.OfDrawn(visual).Shapes);

        Assert.Equal(Square.X, shape.Bounds.X, Tolerance);
        Assert.Equal(Square.Width, shape.Bounds.Width, Tolerance);
        Assert.True(shape.IsPaintedWith(Brushes.Red));
    });

    [Fact]
    public Task OfDrawn_fails_for_a_visual_that_drew_nothing() => wpf.RunAsync(() =>
    {
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => DrawingRecording.OfDrawn(new DrawingVisual()));
    });

    [Fact]
    public Task A_run_of_blanks_is_recorded_as_text_with_no_extent_instead_of_failing() => wpf.RunAsync(() =>
    {
        var visual = new DrawingVisual();
        using (DrawingContext context = visual.RenderOpen())
        {
            var blanks = new FormattedText("   ", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), FontSize, Brushes.Black, 1);
            context.DrawText(blanks, new Point(5, 5));
        }

        RecordedShape text = Assert.Single(DrawingRecording.Of(visual).Shapes);

        Assert.True(text.IsText);
        Assert.Equal(0, text.Bounds.Width, Tolerance);
    });
}
