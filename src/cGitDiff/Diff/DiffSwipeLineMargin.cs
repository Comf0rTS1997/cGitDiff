using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace cGitDiff.Diff;

/// <summary>Turns the swipe position (0 to 1) and the width of the picture into the left margin that puts the swipe line on the edge of the new image.</summary>
public sealed class DiffSwipeLineMargin : IMultiValueConverter
{
    private const int ValueCount = 2;
    private const double HalfLine = 0.5;

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length != ValueCount || values[0] is not double fraction || values[1] is not double width || double.IsNaN(width))
        {
            return new Thickness(0);
        }

        return new Thickness(Math.Max(0, (Math.Clamp(fraction, 0, 1) * width) - HalfLine), 0, 0, 0);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
