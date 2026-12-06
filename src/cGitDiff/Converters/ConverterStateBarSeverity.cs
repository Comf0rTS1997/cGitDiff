using System.Globalization;
using System.Windows.Data;
using Wpf.Ui.Controls;
using cGitDiff.Shell;

namespace cGitDiff.Converters;

/// <summary>Maps a state bar severity to the matching InfoBar severity.</summary>
public sealed class ConverterStateBarSeverity : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            ShellStateBarSeverity.Success => InfoBarSeverity.Success,
            ShellStateBarSeverity.Warning => InfoBarSeverity.Warning,
            ShellStateBarSeverity.Error => InfoBarSeverity.Error,
            _ => InfoBarSeverity.Informational,
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
