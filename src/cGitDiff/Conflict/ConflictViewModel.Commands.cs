using CommunityToolkit.Mvvm.Input;
using cGitDiff.Core.Conflict;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Settings;
using cGitDiff.Toasts;
using cGitDiff.Core.Merge;

namespace cGitDiff.Conflict;

public sealed partial class ConflictViewModel
{
    public const string EditedByHandMessage = "The result was edited by hand, so the chunk buttons are off. Use Reset result to get them back.";

    private const string TakeNeedsBothSidesMessage = "Take ours or theirs applies to a file both sides changed. Use Keep or Delete for this one.";
    private const string KeepNeedsOneSideMessage = "Keep and Delete apply to a file only one side changed or deleted. Use ours, theirs or the editor for this one.";
    private const string KeepChoice = "Keep the file";
    private const string DeleteChoice = "Delete the file";
    private const string DeletionTitle = "How do you want to resolve this?";
    private const string DeletionConfirm = "Resolve";
    private const string AllResolvedMessage = "All conflicts are resolved. Continue from the bar above.";

    [RelayCommand]
    private void PreviousFile()
    {
        MoveFile(-1);
    }

    [RelayCommand]
    private void NextFile()
    {
        MoveFile(1);
    }

    [RelayCommand(CanExecute = nameof(CanContinue))]
    private async Task ContinueAsync()
    {
        if (workspace.Repo is not { } repo || StoppedKind == RepoStateKind.None)
        {
            return;
        }

        var kind = StoppedKind;
        var result = await runner.RunAsync(new OperationRequest<MergeOperationOutcome>(ContinueLabel, (_, token) => continuation.ContinueAsync(repo, kind, token), RepoChangeFlags.All));

        if (result.IsSuccess && result.Value == MergeOperationOutcome.Stopped)
        {
            toasts.Warning($"The {KindName(kind)} stopped again; check the bar above.");
        }
    }

    [RelayCommand]
    private void NextChunk()
    {
        MoveChunk(1);
    }

    [RelayCommand]
    private void PreviousChunk()
    {
        MoveChunk(-1);
    }

    [RelayCommand]
    private void UseChunk(ConflictChunkChoice? choice)
    {
        if (choice is null || Resolution is not { } model)
        {
            return;
        }

        if (!model.Pick(choice.Index, choice.Resolution))
        {
            toasts.Warning(EditedByHandMessage);
            return;
        }

        CurrentChunk = choice.Index;
        RaiseResultStateChanged();
    }

    [RelayCommand]
    private void ResetChunk()
    {
        UseChunk(new ConflictChunkChoice(CurrentChunk, ConflictResolution.Unresolved));
    }

    [RelayCommand]
    private void AllOurs()
    {
        PickAll(ConflictResolution.Ours);
    }

    [RelayCommand]
    private void AllTheirs()
    {
        PickAll(ConflictResolution.Theirs);
    }

    [RelayCommand]
    private void ResetResult()
    {
        Resolution?.DiscardEdits();
        RaiseResultStateChanged();
    }

    [RelayCommand]
    private async Task MarkResolvedAsync()
    {
        if (SelectedFile is not { } file || Resolution is not { } model || model.HasMarkers || Content?.Path != file.Path)
        {
            return;
        }

        var text = model.ResultText;
        await ResolveAsync($"Mark {file.FileName} resolved", (repo, token) => conflicts.MarkResolvedAsync(repo, file.Path, text, token));
    }

    [RelayCommand]
    private async Task TakeFileAsync(ConflictSide side)
    {
        if (SelectedFile is not { } file)
        {
            return;
        }

        if (Content is not { IsContentConflict: true })
        {
            toasts.Warning(TakeNeedsBothSidesMessage);
            return;
        }

        await ResolveAsync($"Take {side.ToString().ToLowerInvariant()} of {file.FileName}", (repo, token) => conflicts.TakeAsync(repo, file.Path, side, token));
    }

    [RelayCommand]
    private async Task KeepFileAsync()
    {
        if (SelectedFile is not { } file)
        {
            return;
        }

        if (Content is not { IsContentConflict: false, IsInConflict: true })
        {
            toasts.Warning(KeepNeedsOneSideMessage);
            return;
        }

        await ResolveAsync($"Keep {file.FileName}", (repo, token) => conflicts.KeepAsync(repo, file.Path, token));
    }

    [RelayCommand]
    private async Task DeleteFileAsync()
    {
        if (SelectedFile is not { } file)
        {
            return;
        }

        if (Content is not { IsContentConflict: false, IsInConflict: true })
        {
            toasts.Warning(KeepNeedsOneSideMessage);
            return;
        }

        await ResolveAsync($"Delete {file.FileName}", (repo, token) => conflicts.DeleteAsync(repo, file.Path, token));
    }

    [RelayCommand]
    private async Task ResolveDeletionAsync()
    {
        if (SelectedFile is not { } file)
        {
            return;
        }

        var choices = new[] { new DialogChoice(KeepChoice, "Keep the file as it is on disk."), new DialogChoice(DeleteChoice, "Remove the file from the branch.") };
        var picked = await dialogs.ChooseAsync(new ChoiceDialogRequest(DeletionTitle, $"{file.Path}: {file.KindText.ToLowerInvariant()}.", choices, 0, DeletionConfirm));

        if (picked is null)
        {
            return;
        }

        await ResolveAsync(
            picked == 0 ? $"Keep {file.FileName}" : $"Delete {file.FileName}",
            (repo, token) => picked == 0 ? conflicts.KeepAsync(repo, file.Path, token) : conflicts.DeleteAsync(repo, file.Path, token));
    }

    [RelayCommand]
    private async Task OpenMergeToolAsync()
    {
        if (SelectedFile is not { } file)
        {
            return;
        }

        await ResolveAsync($"Merge tool for {file.FileName}", (repo, token) => conflicts.LaunchMergeToolAsync(repo, file.Path, settings.Get<SettingsGit>().ExternalMergeTool, token));
    }

    [RelayCommand]
    private Task BackAsync()
    {
        return navigator.GoBackAsync();
    }

    private void MoveFile(int step)
    {
        if (Files.Count == 0 || SelectedFile is null)
        {
            return;
        }

        SelectedFile = Files[Math.Clamp(Files.IndexOf(SelectedFile) + step, 0, Files.Count - 1)];
    }

    private void MoveChunk(int step)
    {
        if (ChunkCount > 0)
        {
            CurrentChunk = Math.Clamp(CurrentChunk + step, 0, ChunkCount - 1);
        }
    }

    private void PickAll(ConflictResolution resolution)
    {
        Resolution?.PickAll(resolution);
        RaiseResultStateChanged();
    }

    private async Task ResolveAsync(string label, Func<RepoContext, CancellationToken, Task> work)
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var result = await runner.RunAsync(new OperationRequest<bool>(
            label,
            async (_, token) =>
            {
                await work(repo, token);
                return true;
            },
            RepoChangeFlags.All));

        if (!result.IsSuccess)
        {
            return;
        }

        await ReloadListAsync(pageToken);

        if (Files.Count == 0)
        {
            toasts.Success(AllResolvedMessage);
        }
    }
}
