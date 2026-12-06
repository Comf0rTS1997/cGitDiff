using System.IO;
using cGitDiff.Core.Patch;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Platform;
using cGitDiff.Safety;
using cGitDiff.Toasts;
using cGitDiff.Workspace;

namespace cGitDiff.Patch;

/// <summary>Opens the Apply patch dialog and runs the chosen patch, asking before a git am lands on a protected branch.</summary>
public sealed class PatchActions
{
    private const string DialogTitle = "Apply patch";
    private const string ApplyText = "Apply";
    private const string CancelText = "Cancel";
    private const string StoppedTitle = "The patch stopped";
    private const string AbortText = "Abort git am";
    private const string LeaveText = "Leave it";
    private const string AmActionText = "add the commits of this patch";

    private readonly IWorkspace workspace;
    private readonly IPatchService patches;
    private readonly IRepoRefService refs;
    private readonly IPlatformFileDialogService files;
    private readonly IOperationRunner runner;
    private readonly IDialogService dialogs;
    private readonly ISafetyGuard safety;
    private readonly IToastService toasts;

    public PatchActions(
        IWorkspace workspace,
        IPatchService patches,
        IRepoRefService refs,
        IPlatformFileDialogService files,
        IOperationRunner runner,
        IDialogService dialogs,
        ISafetyGuard safety,
        IToastService toasts)
    {
        this.workspace = workspace;
        this.patches = patches;
        this.refs = refs;
        this.files = files;
        this.runner = runner;
        this.dialogs = dialogs;
        this.safety = safety;
        this.toasts = toasts;
    }

    public bool HasRepository => workspace.Repo is not null;

    public async Task ApplyPatchAsync()
    {
        if (workspace.Repo is not { } repo)
        {
            return;
        }

        var dialog = new PatchDialogViewModel(patches, files, repo, PatchDialogViewModel.TypingDelay);

        if (await dialogs.ShowCustomAsync(new CustomDialogRequest(DialogTitle, dialog, ApplyText, CancelText)))
        {
            await ApplyAsync(repo, dialog.PatchFile.Trim(), dialog.Mode);
        }
    }

    public async Task ApplyAsync(RepoContext repo, string patchPath, PatchApplyMode mode)
    {
        if (mode == PatchApplyMode.Commit && !await ConfirmBranchAsync(repo))
        {
            return;
        }

        var name = Path.GetFileName(patchPath);
        var request = new OperationRequest<PatchApplyResult>($"Apply {name}", (_, cancellationToken) => patches.ApplyAsync(repo, patchPath, mode, cancellationToken), RepoChangeFlags.All);
        var result = await runner.RunAsync(request);

        if (!result.IsSuccess)
        {
            return;
        }

        if (result.Value!.Succeeded)
        {
            toasts.Success($"Applied {name}.");
            return;
        }

        await OfferAbortAsync(repo, result.Value);
    }

    private async Task<bool> ConfirmBranchAsync(RepoContext repo)
    {
        var snapshot = await refs.GetRefsAsync(repo, CancellationToken.None);
        return snapshot.Head.BranchName is not { } branch || await safety.ConfirmProtectedBranchAsync(branch, AmActionText);
    }

    private async Task OfferAbortAsync(RepoContext repo, PatchApplyResult stopped)
    {
        var message = $"{stopped.Message}\n\nAbort to put the branch back as it was, or leave it, fix the files and continue with git am.";

        if (stopped.CanAbort && await dialogs.ConfirmAsync(new ConfirmDialogRequest(StoppedTitle, message, AbortText, LeaveText)))
        {
            var aborted = await runner.RunWriteAsync("Abort git am", false, cancellationToken => patches.AbortAmAsync(repo, cancellationToken));

            if (aborted.IsSuccess)
            {
                toasts.Info("git am was aborted. The branch is back as it was.");
            }
        }
    }
}
