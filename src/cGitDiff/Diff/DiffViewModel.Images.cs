using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;

namespace cGitDiff.Diff;

/// <summary>How two versions of an image are compared.</summary>
public enum DiffImageMode
{
    SideBySide,
    Swipe,
    OnionSkin,
}

public sealed partial class DiffViewModel
{
    /// <summary>An image bigger than this is not decoded for the preview; the view shows its size like any binary file.</summary>
    private const long MaxImageBytes = 32L * 1024 * 1024;
    private const double BlendMaximum = 100;
    private const double InitialBlend = 50;

    [ObservableProperty]
    private BitmapSource? oldImage;

    [ObservableProperty]
    private BitmapSource? newImage;

    [ObservableProperty]
    private DiffImageMode imageMode = DiffImageMode.SideBySide;

    /// <summary>The swipe position or onion opacity, 0 to 100.</summary>
    [ObservableProperty]
    private double imageBlend = InitialBlend;

    [ObservableProperty]
    private string? imageError;

    private static bool IsTooLargeToDraw(DiffFile file)
    {
        return (file.OldSize ?? 0) > MaxImageBytes || (file.NewSize ?? 0) > MaxImageBytes;
    }

    public bool HasBothImages => OldImage is not null && NewImage is not null;

    public bool IsSideBySide => ImageMode == DiffImageMode.SideBySide || !HasBothImages;

    public bool IsSwipe => ImageMode == DiffImageMode.Swipe && HasBothImages;

    public bool IsOnionSkin => ImageMode == DiffImageMode.OnionSkin && HasBothImages;

    public bool ShowBlend => IsSwipe || IsOnionSkin;

    public double SwipeFraction => ImageBlend / BlendMaximum;

    public string OldImageCaption => CaptionOf("Before", OldImage, Source?.OldSize);

    public string NewImageCaption => CaptionOf("After", NewImage, Source?.NewSize);

    partial void OnOldImageChanged(BitmapSource? value)
    {
        NotifyImageDerived();
    }

    partial void OnNewImageChanged(BitmapSource? value)
    {
        NotifyImageDerived();
    }

    partial void OnImageModeChanged(DiffImageMode value)
    {
        NotifyImageDerived();
    }

    partial void OnImageBlendChanged(double value)
    {
        OnPropertyChanged(nameof(SwipeFraction));
    }

    [RelayCommand]
    private void SetImageMode(DiffImageMode newMode)
    {
        ImageMode = newMode;
    }

    private IAsyncRelayCommand<ContentLoad>? loadImagesCommand;

    private IAsyncRelayCommand<ContentLoad> LoadImagesCommand => loadImagesCommand ??= new AsyncRelayCommand<ContentLoad>(LoadImagesAsync, AsyncRelayCommandOptions.AllowConcurrentExecutions);

    private async Task LoadImagesAsync(ContentLoad? request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (Location is null || Source is null || contents is null)
        {
            return;
        }

        DiffLocation where = Location;
        DiffFile file = Source;

        try
        {
            ImageError = null;
            OldImage = file.Status == DiffFileChangeStatus.Added ? null : await ReadImageAsync(where, DiffSide.Old, file.OldPath ?? file.Path, request.Token);
            NewImage = file.Status == DiffFileChangeStatus.Deleted ? null : await ReadImageAsync(where, DiffSide.New, file.Path, request.Token);
        }
        catch (OperationCanceledException) when (request.Token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error) when (error is GitError or IOException or UnauthorizedAccessException)
        {
            ImageError = error.Message;
        }
    }

    private async Task<BitmapSource?> ReadImageAsync(DiffLocation where, DiffSide side, string path, CancellationToken cancellationToken)
    {
        byte[] bytes = await contents!.ReadSideAsync(where.Repo, where.Target, side, path, cancellationToken);
        BitmapSource? image = await Task.Run(() => DiffImageDecoder.Decode(bytes), cancellationToken);

        // The decode ran on a pool thread; a file switched to meanwhile must not receive this file's picture.
        cancellationToken.ThrowIfCancellationRequested();
        return image;
    }

    private void NotifyImageDerived()
    {
        OnPropertyChanged(nameof(HasBothImages));
        OnPropertyChanged(nameof(IsSideBySide));
        OnPropertyChanged(nameof(IsSwipe));
        OnPropertyChanged(nameof(IsOnionSkin));
        OnPropertyChanged(nameof(ShowBlend));
        OnPropertyChanged(nameof(OldImageCaption));
        OnPropertyChanged(nameof(NewImageCaption));
    }

    private static string CaptionOf(string label, BitmapSource? image, long? size)
    {
        string dimensions = image is null ? string.Empty : $" · {image.PixelWidth} × {image.PixelHeight}";
        return $"{label}{dimensions} · {DiffSizeText.Format(size)}";
    }
}
