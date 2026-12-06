using cGitDiff.Dialogs;
using cGitDiff.Settings;

namespace cGitDiff.Safety;

/// <summary>One per shell window, because the questions it asks appear in that window.</summary>
public sealed class SafetyGuard : ISafetyGuard
{
    private const string ProtectedTitle = "Protected branch";
    private const string ProtectedConfirmText = "Continue";
    private const string CancelText = "Cancel";

    private readonly ISettingsStore settings;
    private readonly IDialogService dialogs;

    public SafetyGuard(ISettingsStore settings, IDialogService dialogs)
    {
        this.settings = settings;
        this.dialogs = dialogs;
    }

    public bool IsProtectedBranch(string branchName)
    {
        return SafetyBranchPatterns.IsMatch(settings.Get<SafetySettings>().ProtectedBranchPatterns, branchName);
    }

    public async Task<bool> ConfirmProtectedBranchAsync(string branchName, string actionText)
    {
        if (!IsProtectedBranch(branchName))
        {
            return true;
        }

        var message = $"{branchName} is a protected branch. You are about to {actionText}.";
        return await dialogs.ConfirmAsync(new ConfirmDialogRequest(ProtectedTitle, message, ProtectedConfirmText, CancelText));
    }

    public async Task<bool> ConfirmDestructiveAsync(SafetyAction action, DangerDialogRequest request)
    {
        if (!AsksFirst(action))
        {
            return true;
        }

        return await dialogs.ConfirmDangerAsync(request);
    }

    private bool AsksFirst(SafetyAction action)
    {
        var safety = settings.Get<SafetySettings>();
        return action switch
        {
            SafetyAction.Discard => safety.ConfirmDiscard,
            SafetyAction.Clean => safety.ConfirmClean,
            SafetyAction.DeleteBranch => safety.ConfirmDeleteBranch,
            SafetyAction.DeleteRemoteRef => safety.ConfirmDeleteRemoteRef,
            SafetyAction.ForcePush => safety.ConfirmForcePush,
            SafetyAction.DropStash => safety.ConfirmDropStash,
            _ => true,
        };
    }
}
