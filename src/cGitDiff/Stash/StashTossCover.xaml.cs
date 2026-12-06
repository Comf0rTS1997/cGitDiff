using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace cGitDiff.Stash;

/// <summary>The acrylic cover over the rows of a stash while git works: the rows blurred once, a smoke tint, a fine grain and a ring.</summary>
public partial class StashTossCover : UserControl
{
    /// <summary>The blur of the rows in device-independent pixels, enough to make their text unreadable.</summary>
    public const double BlurRadius = 10;

    private const string BackdropBrushKey = "LayerSolidBrush";
    private const string RadiusKey = "RRadius";
    private const int GrainSize = 64;
    private const int GrainSeed = 11;
    private const int BytesPerPixel = 4;
    private const double DpiBase = 96;

    private static readonly Brush GrainBrush = CreateGrain();

    public StashTossCover()
    {
        InitializeComponent();
        Grain.Fill = GrainBrush;
    }

    /// <summary>Lays the cover over the rows the tiles photographed, clipped to their bands, blurring their pictures once for the whole wait.</summary>
    internal void Cover(IReadOnlyList<StashTossTile> tiles, FrameworkElement overlay)
    {
        IReadOnlyList<Rect> bands = StashTossCoverShape.Bands(tiles.Select(tile => tile.Bounds));
        Rect bounds = StashTossCoverShape.Bounds(bands);
        double radius = ((CornerRadius)overlay.FindResource(RadiusKey)).TopLeft;
        Point ring = StashTossCoverShape.RingCenter(bands);
        Width = bounds.Width;
        Height = bounds.Height;
        Canvas.SetLeft(this, bounds.Left);
        Canvas.SetTop(this, bounds.Top);
        Clip = StashTossCoverShape.Outline(bands, bounds.TopLeft, radius);
        Backdrop.Source = Blur(tiles, bounds, (Brush)overlay.FindResource(BackdropBrushKey), VisualTreeHelper.GetDpi(overlay));
        Canvas.SetLeft(Ring, ring.X - bounds.Left - (Ring.Width * StashTossMotion.Half));
        Canvas.SetTop(Ring, ring.Y - bounds.Top - (Ring.Height * StashTossMotion.Half));
    }

    private static BitmapSource Blur(IReadOnlyList<StashTossTile> tiles, Rect bounds, Brush backdrop, DpiScale dpi)
    {
        var drawing = new DrawingVisual { Effect = new BlurEffect { Radius = BlurRadius, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Quality } };

        using (DrawingContext context = drawing.RenderOpen())
        {
            // The backdrop reaches past the edges, so the blur does not fade the rim of the cover into the list below.
            context.DrawRectangle(backdrop, null, new Rect(-BlurRadius, -BlurRadius, bounds.Width + (2 * BlurRadius), bounds.Height + (2 * BlurRadius)));

            foreach (StashTossTile tile in tiles)
            {
                context.DrawImage(tile.Picture.Source, new Rect(tile.Bounds.Left - bounds.Left, tile.Bounds.Top - bounds.Top, tile.Bounds.Width, tile.Bounds.Height));
            }
        }

        int pixelWidth = Math.Max(1, (int)Math.Round(bounds.Width * dpi.DpiScaleX));
        int pixelHeight = Math.Max(1, (int)Math.Round(bounds.Height * dpi.DpiScaleY));
        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        bitmap.Freeze();
        return bitmap;
    }

    private static ImageBrush CreateGrain()
    {
        var random = new Random(GrainSeed);
        var pixels = new byte[GrainSize * GrainSize * BytesPerPixel];

        for (int index = 0; index < pixels.Length; index += BytesPerPixel)
        {
            byte level = (byte)random.Next(byte.MaxValue + 1);
            pixels[index] = level;
            pixels[index + 1] = level;
            pixels[index + 2] = level;
            pixels[index + 3] = byte.MaxValue;
        }

        BitmapSource tile = BitmapSource.Create(GrainSize, GrainSize, DpiBase, DpiBase, PixelFormats.Pbgra32, null, pixels, GrainSize * BytesPerPixel);
        tile.Freeze();
        var brush = new ImageBrush(tile) { TileMode = TileMode.Tile, Stretch = Stretch.None, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, GrainSize, GrainSize) };
        brush.Freeze();
        return brush;
    }
}
