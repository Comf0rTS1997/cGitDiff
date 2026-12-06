using System.Globalization;
using System.IO;
using System.Windows.Data;
using cGitDiff.Core.Diff;

namespace cGitDiff.Stash;

/// <summary>Shows only the bare file name of a changed file, since the dialog keeps the full path for the tooltip.</summary>
public sealed class StashFileNameConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is DiffFileChange change ? Path.GetFileName(change.Path) : string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

/// <summary>Turns the status of a changed file into the letter the status badge style keys on.</summary>
public sealed class StashStatusLetterConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is DiffFileChange change ? LetterOf(change.Status) : string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }

    public static string LetterOf(DiffFileChangeStatus status)
    {
        return status switch
        {
            DiffFileChangeStatus.Added => "A",
            DiffFileChangeStatus.Deleted => "D",
            DiffFileChangeStatus.Renamed => "R",
            DiffFileChangeStatus.Copied => "C",
            DiffFileChangeStatus.Unmerged => "U",
            _ => "M",
        };
    }
}
