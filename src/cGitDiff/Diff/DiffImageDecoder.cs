using System.IO;
using System.Windows.Media.Imaging;

namespace cGitDiff.Diff;

/// <summary>Decodes image bytes into a frozen bitmap that any thread may hand to the UI.</summary>
public static class DiffImageDecoder
{
    /// <summary>The first frame of the image, or null when the bytes are not an image the system can read.</summary>
    public static BitmapSource? Decode(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapFrame frame = decoder.Frames[0];
            frame.Freeze();
            return frame;
        }
        catch (Exception error) when (error is NotSupportedException or FileFormatException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }
}
