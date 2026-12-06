using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Diff;
using cGitDiff.Dialogs;
using cGitDiff.Safety;

namespace cGitDiff.Diff;

public sealed partial class DiffViewModel
{
    private const string DiscardTitle = "Discard changes";
    private const string DiscardConfirm = "Discard";
    private const string CancelText = "Cancel";

    public bool HasSelection => !Selection.IsEmpty;

    public string SelectionText => Selection.Count == 1 ? "1 line selected" : $"{Selection.Count} lines selected";

    public bool CanStageSelection => HasSelection && StagingSide == DiffStagingSide.Unstaged && CanStageFromSource;

    public bool CanDiscardSelection => HasSelection && StagingSide == DiffStagingSide.Unstaged && CanStageSource;

    public bool CanUnstageSelection => HasSelection && StagingSide == DiffStagingSide.Staged && CanStageSource;

    partial void OnSelectionChanged(DiffSelection value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(CanStageSelection));
        OnPropertyChanged(nameof(CanDiscardSelection));
        OnPropertyChanged(nameof(CanUnstageSelection));
    }

    /// <summary>Selects a change line for line staging; extend selects the range from the last picked line.</summary>
    public void SelectLine(int hunkIndex, int lineIndex, bool extend)
    {
        if (Source is null || !CanStageSource || hunkIndex < 0 || hunkIndex >= Source.Hunks.Length)
        {
            return;
        }

        DiffHunk hunk = Source.Hunks[hunkIndex];

        if (lineIndex < 0 || lineIndex >= hunk.Lines.Length || hunk.Lines[lineIndex].Kind is not (DiffLineKind.Added or DiffLineKind.Removed))
        {
            return;
        }

        Selection = extend ? Selection.ExtendTo(hunk, hunkIndex, lineIndex) : Selection.Toggle(hunkIndex, lineIndex);
    }

    [RelayCommand]
    private void ClearSelection()
    {
        Selection = DiffSelection.Empty;
    }

    [RelayCommand]
    private void StageHunk(int hunkIndex)
    {
        if (Source is { } file)
        {
            RaiseHunk(DiffStagingAction.Stage, file, hunkIndex);
        }
    }

    [RelayCommand]
    private void UnstageHunk(int hunkIndex)
    {
        if (Source is { } file)
        {
            RaiseHunk(DiffStagingAction.Unstage, file, hunkIndex);
        }
    }

    [RelayCommand]
    private async Task DiscardHunkAsync(int hunkIndex)
    {
        DiffFile? file = Source;

        if (file is null || hunkIndex < 0 || hunkIndex >= file.Hunks.Length || !await ConfirmDiscardAsync("The changes of this hunk are removed from the file on disk. You cannot undo this."))
        {
            return;
        }

        // The diff may have reloaded while the dialog was open; the discard goes on only if the same hunk still sits at that index.
        if (Source is { } current && StillShows(current, file, hunkIndex))
        {
            RaiseHunk(DiffStagingAction.Discard, current, hunkIndex);
        }
    }

    [RelayCommand]
    private void StageSelectedLines()
    {
        if (Source is { } file)
        {
            RaiseLines(DiffStagingAction.Stage, file, Selection);
        }
    }

    [RelayCommand]
    private void UnstageSelectedLines()
    {
        if (Source is { } file)
        {
            RaiseLines(DiffStagingAction.Unstage, file, Selection);
        }
    }

    [RelayCommand]
    private async Task DiscardSelectedLinesAsync()
    {
        DiffFile? file = Source;
        DiffSelection selection = Selection;

        if (file is null || selection.IsEmpty || !await ConfirmDiscardAsync(DescribeLinesToDiscard(selection)))
        {
            return;
        }

        if (Source is { } current && StillShows(current, file, selection.HunkIndex))
        {
            RaiseLines(DiffStagingAction.Discard, current, selection);
        }
    }

    private static bool StillShows(DiffFile current, DiffFile asked, int hunkIndex)
    {
        return ReferenceEquals(current, asked)
            || (hunkIndex < current.Hunks.Length && hunkIndex < asked.Hunks.Length && current.Path == asked.Path && DiffContentComparison.HaveSameHunk(current.Hunks[hunkIndex], asked.Hunks[hunkIndex]));
    }

    private static string DescribeLinesToDiscard(DiffSelection selection)
    {
        return selection.Count == 1
            ? "This line is removed from the file on disk. You cannot undo this."
            : $"These {selection.Count} lines are removed from the file on disk. You cannot undo this.";
    }

    private async Task<bool> ConfirmDiscardAsync(string consequence)
    {
        if (safety is null)
        {
            throw new InvalidOperationException("This view model has no safety guard; create it through dependency injection to discard changes.");
        }

        return await safety.ConfirmDestructiveAsync(SafetyAction.Discard, new DangerDialogRequest(DiscardTitle, consequence, DiscardConfirm, CancelText));
    }

    private void RaiseHunk(DiffStagingAction action, DiffFile file, int hunkIndex)
    {
        if (!CanRaise(action) || hunkIndex < 0 || hunkIndex >= file.Hunks.Length)
        {
            return;
        }

        bool reverse = action != DiffStagingAction.Stage;
        string patch = DiffPatchBuilder.BuildHunkPatch(file, hunkIndex, reverse);
        RequestStaging(new DiffStagingRequest(action, DiffStagingScope.Hunk, file.Path, patch, reverse, TargetOf(action)));
        Selection = DiffSelection.Empty;
    }

    private void RaiseLines(DiffStagingAction action, DiffFile file, DiffSelection selection)
    {
        if (!CanRaise(action) || selection.IsEmpty || selection.HunkIndex >= file.Hunks.Length)
        {
            return;
        }

        bool reverse = action != DiffStagingAction.Stage;
        string patch = DiffPatchBuilder.BuildLinePatch(file, selection.HunkIndex, selection.Lines, reverse);
        RequestStaging(new DiffStagingRequest(action, DiffStagingScope.Lines, file.Path, patch, reverse, TargetOf(action)));
        Selection = DiffSelection.Empty;
    }

    // Stage and discard belong to the unstaged diff, unstage to the staged one; any other pairing is a stale button.
    private bool CanRaise(DiffStagingAction action)
    {
        return action switch
        {
            DiffStagingAction.Stage => StagingSide == DiffStagingSide.Unstaged && CanStageFromSource,
            DiffStagingAction.Discard => StagingSide == DiffStagingSide.Unstaged && CanStageSource,
            _ => StagingSide == DiffStagingSide.Staged && CanStageSource,
        };
    }

    private static DiffStagingTarget TargetOf(DiffStagingAction action)
    {
        return action == DiffStagingAction.Discard ? DiffStagingTarget.WorkingTree : DiffStagingTarget.Index;
    }
}
