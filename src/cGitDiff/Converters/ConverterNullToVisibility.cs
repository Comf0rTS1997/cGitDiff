using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace cGitDiff.Converters;

/// <summary>Visible when the bound value is not null, collapsed when it is null.</summary>
public sealed class ConverterNullToVisibility : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is null ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
