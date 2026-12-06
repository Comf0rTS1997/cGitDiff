using System.Globalization;
using System.Windows.Data;

namespace cGitDiff.Converters;

/// <summary>Turns an author name into the one or two initials an avatar shows.</summary>
public sealed class ConverterAvatarInitials : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is string name ? ConverterAvatarName.Initials(name) : string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
