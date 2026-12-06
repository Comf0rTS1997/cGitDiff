using System.IO;
using cGitDiff.Blame;
using cGitDiff.Diff;
using cGitDiff.Platform;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Changes;

/// <summary>Answers the open, blame, copy and save requests of the diff view, which the host page has to fulfil.</summary>
public sealed class ChangesDiffRequests
{
    private const string PatchFilter = "Patch files|*.patch;*.diff|All files|*.*";
    private const string PatchExtension = ".patch";
    private const string SaveTitle = "Save patch";

    private readonly IWorkspace workspace;
    private readonly ChangesLauncher launcher;
    private readonly IPlatformClipboardService clipboard;
    private readonly IPlatformFileDialogService fileDialogs;
    private readonly IWorkspaceNavigator navigator;
    private readonly IToastService toasts;

    public ChangesDiffRequests(
        IWorkspace workspace,
        ChangesLauncher launcher,
        IPlatformClipboardService clipboard,
        IPlatformFileDialogService fileDialogs,
        IWorkspaceNavigator navigator,
        IToastService toasts)
    {
        this.workspace = workspace;
        this.launcher = launcher;
        this.clipboard = clipboard;
        this.fileDialogs = fileDialogs;
        this.navigator = navigator;
        this.toasts = toasts;
    }

    public void Attach(DiffViewModel diff)
    {
        diff.OpenFileRequested += OnOpenFile;
        diff.BlameRequested += OnBlame;
        diff.CopyPatchRequested += OnCopyPatch;
        diff.SavePatchRequested += OnSavePatch;
    }

    private void OnOpenFile(object? sender, DiffFileRequest request)
    {
        if (workspace.Repo is { } repo)
        {
            launcher.OpenFile(Path.Combine(repo.WorktreeRoot, request.Path));
        }
    }

    private async void OnBlame(object? sender, DiffFileRequest request)
    {
        int? line = request.Line > 0 ? request.Line : null;
        await navigator.NavigateAsync(WorkspacePageKeys.Blame, new BlamePageRequest(request.Path, null, line));
    }

    private void OnCopyPatch(object? sender, DiffPatchRequest request)
    {
        clipboard.SetText(request.Patch);
        toasts.Success("Patch copied");
    }

    private async void OnSavePatch(object? sender, DiffPatchRequest request)
    {
        string? target = fileDialogs.PickFileToSave(SaveTitle, Path.GetFileName(request.Path) + PatchExtension, PatchFilter);

        if (target is null)
        {
            return;
        }

        try
        {
            await File.WriteAllTextAsync(target, request.Patch);
            toasts.Success($"Patch saved to {target}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            toasts.Error($"The patch could not be saved: {exception.Message}");
        }
    }
}
