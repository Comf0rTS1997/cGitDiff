using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace cGitDiff.Tests.Support;

/// <summary>Tells whether this session can rasterize at all, so a figure that times a render is never taken from a render that drew nothing.</summary>
public static class PerfRasterProbe
{
    private const int Size = 8;
    private const double Dpi = 96;
    private const int BytesPerPixel = 4;
    private const int AlphaOffset = 3;

    /// <summary>Renders one red square into a small bitmap and says whether a pixel came out; call it on the thread that owns the visuals.</summary>
    public static bool Draws()
    {
        var visual = new DrawingVisual();

        using (DrawingContext context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.Red, null, new Rect(0, 0, Size, Size));
        }

        var bitmap = new RenderTargetBitmap(Size, Size, Dpi, Dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixel = new byte[BytesPerPixel];
        bitmap.CopyPixels(new Int32Rect(Size / 2, Size / 2, 1, 1), pixel, BytesPerPixel, 0);
        return pixel[AlphaOffset] != 0;
    }
}
