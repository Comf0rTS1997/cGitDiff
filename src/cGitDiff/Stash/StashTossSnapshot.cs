using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace cGitDiff.Stash;

/// <summary>An image of an element of the app's own visual tree, made with the element's DPI so it stays sharp when it is scaled down.</summary>
internal static class StashTossSnapshot
{
    /// <summary>Takes a picture of the given part of an element, with the element's DPI so it stays sharp when it is scaled down.</summary>
    public static BitmapSource Capture(FrameworkElement element, Rect region)
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(element);
        int pixelWidth = Math.Max(1, (int)Math.Round(region.Width * dpi.DpiScaleX));
        int pixelHeight = Math.Max(1, (int)Math.Round(region.Height * dpi.DpiScaleY));
        var whole = new Rect(-region.X, -region.Y, element.ActualWidth, element.ActualHeight);
        var brush = new VisualBrush(element);
        var drawing = new DrawingVisual();

        using (DrawingContext context = drawing.RenderOpen())
        {
            context.DrawRectangle(brush, null, whole);
        }

        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        bitmap.Freeze();
        return bitmap;
    }
}
