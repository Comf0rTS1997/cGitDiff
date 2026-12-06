using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Diff;

namespace cGitDiff.Diff;

public sealed partial class DiffViewModel
{
    private const string LargeFileNoteText = "Large file: unchanged regions collapsed";

    private bool wantsWholeFile;
    private string? largeFileOpenedPath;

    public string WholeFileToolTip => IsWholeFile ? "Collapse unchanged regions" : "Show whole file";

    /// <summary>A quiet note for the header while a file too long to show whole stays collapsed, or null when there is nothing to say.</summary>
    public string? LargeFileNote => IsLargeFileCollapsed && Document is { } document && document.Gaps.Any(gap => gap.Count > 0) ? LargeFileNoteText : null;

    /// <summary>Flips this view between the whole file and the unchanged regions collapsed; the hunks stay as git made them, and the setting that decides how a view opens is not touched.</summary>
    [RelayCommand]
    private void ToggleWholeFile()
    {
        bool opensWhole = !IsWholeFile;
        wantsWholeFile = opensWhole;
        largeFileOpenedPath = opensWhole ? Source?.Path : null;
        ApplyWholeFile();
    }

    // The choice of a view, which a change of the default in the settings replaces.
    private void ChooseWholeFile(bool isWhole)
    {
        if (isWhole == wantsWholeFile)
        {
            return;
        }

        wantsWholeFile = isWhole;
        largeFileOpenedPath = null;
        ApplyWholeFile();
    }

    private void ApplyWholeFile()
    {
        RefreshWholeFile();
        RebuildDocument();
    }

    // What is shown follows the choice of the view and the length of the file, which is only known once its lines are read.
    private void RefreshWholeFile()
    {
        bool isTooLong = LineCountOfFile() > DiffSettings.WholeFileMaxLines;
        bool isOpenedByHand = largeFileOpenedPath is not null && largeFileOpenedPath == Source?.Path;
        IsLargeFileCollapsed = wantsWholeFile && isTooLong && !isOpenedByHand;
        IsWholeFile = wantsWholeFile && !IsLargeFileCollapsed;
        expansion = IsWholeFile ? DiffExpansion.WholeFile : DiffExpansion.Empty;
        OnPropertyChanged(nameof(WholeFileToolTip));
        OnPropertyChanged(nameof(LargeFileNote));
    }

    // The lines of the side that is shown in full: the new side, or the old one for a deleted file, whose lines are all in the diff.
    private int LineCountOfFile()
    {
        if (Source is { Status: DiffFileChangeStatus.Deleted, Hunks.Length: > 0 } deleted)
        {
            DiffHunk last = deleted.Hunks[^1];
            return last.OldStart + last.OldCount - 1;
        }

        return newSideLines?.Length ?? 0;
    }

    partial void OnDocumentChanged(DiffDocumentModel? value)
    {
        OnPropertyChanged(nameof(LargeFileNote));
    }
}
