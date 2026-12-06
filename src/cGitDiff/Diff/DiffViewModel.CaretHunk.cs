using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Diff;

namespace cGitDiff.Diff;

public sealed partial class DiffViewModel
{
    /// <summary>The value of CaretHunkIndex when the caret sits in no hunk.</summary>
    public const int NoHunk = -1;

    /// <summary>The reason when no diff is open to act on.</summary>
    public const string NoDiffReason = "Open a diff and put the caret inside a hunk first.";
    private const string ReadOnlyReason = "This diff is read-only; hunks are staged, unstaged and discarded in the Changes view.";
    private const string NotPatchableReason = "This file cannot be changed hunk by hunk because it is binary, an LFS file, a submodule or a type change.";
    private const string AlreadyStagedReason = "These changes are already staged; use Unstage hunk.";
    private const string NotStagedReason = "These changes are not staged; use Stage hunk.";
    private const string StagedDiscardReason = "Staged changes cannot be discarded; unstage the hunk first.";
    private const string WhitespaceReason = "Stage needs the diff with whitespace changes shown; switch the whitespace setting back.";
    private const string NoHunkReason = "The caret is not inside a hunk; click a line of the hunk first.";

    /// <summary>The index of the hunk the caret sits in, or NoHunk; the view keeps it current as the caret moves.</summary>
    public int CaretHunkIndex { get; private set; } = NoHunk;

    public void SetCaretHunk(int hunkIndex)
    {
        CaretHunkIndex = hunkIndex;
    }

    /// <summary>Why the hunk at the caret cannot take this action now, or null when it can.</summary>
    public string? HunkActionBlockedReason(DiffStagingAction action)
    {
        if (Source is not { } file)
        {
            return NoDiffReason;
        }

        if (!IsStagingMode || IsReadOnly || StagingSide is null)
        {
            return ReadOnlyReason;
        }

        if (!CanStageSource)
        {
            return NotPatchableReason;
        }

        string? sideReason = SideReason(action);

        if (sideReason is not null)
        {
            return sideReason;
        }

        return CaretHunkIndex < 0 || CaretHunkIndex >= file.Hunks.Length ? NoHunkReason : null;
    }

    private string? SideReason(DiffStagingAction action)
    {
        return action switch
        {
            DiffStagingAction.Stage when StagingSide != DiffStagingSide.Unstaged => AlreadyStagedReason,
            DiffStagingAction.Stage when !CanStageFromSource => WhitespaceReason,
            DiffStagingAction.Unstage when StagingSide != DiffStagingSide.Staged => NotStagedReason,
            DiffStagingAction.Discard when StagingSide != DiffStagingSide.Unstaged => StagedDiscardReason,
            _ => null,
        };
    }

    [RelayCommand]
    private void StageCaretHunk()
    {
        StageHunk(CaretHunkIndex);
    }

    [RelayCommand]
    private void UnstageCaretHunk()
    {
        UnstageHunk(CaretHunkIndex);
    }

    [RelayCommand]
    private Task DiscardCaretHunkAsync()
    {
        return DiscardHunkAsync(CaretHunkIndex);
    }
}
