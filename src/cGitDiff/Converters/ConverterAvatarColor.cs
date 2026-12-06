using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace cGitDiff.Converters;

/// <summary>Picks the avatar background of an author name from the AvatarPalette brushes in the resources.</summary>
public sealed class ConverterAvatarColor : IValueConverter
{
    private const string PaletteKeyFormat = "AvatarPalette{0}Brush";

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var name = value as string ?? string.Empty;
        var key = string.Format(CultureInfo.InvariantCulture, PaletteKeyFormat, ConverterAvatarName.PaletteIndex(name));
        return Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
