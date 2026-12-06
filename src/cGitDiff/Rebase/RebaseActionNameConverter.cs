using System.Globalization;
using System.Windows.Data;

namespace cGitDiff.Rebase;

/// <summary>Shows an action the way git spells it in the todo list, in lower case.</summary>
public sealed class RebaseActionNameConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value?.ToString()?.ToLowerInvariant() ?? string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
