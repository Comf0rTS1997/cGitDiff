using cGitDiff.Dialogs;

namespace cGitDiff.Safety;

/// <summary>The one place that asks before a risky action, so protected branches and confirm toggles behave the same everywhere.</summary>
public interface ISafetyGuard
{
    bool IsProtectedBranch(string branchName);

    /// <summary>True when the branch is not protected or the user agreed; actionText completes "You are about to ...".</summary>
    Task<bool> ConfirmProtectedBranchAsync(string branchName, string actionText);

    /// <summary>True when the toggle for the action is off, or the user confirmed; a hard reset always asks.</summary>
    Task<bool> ConfirmDestructiveAsync(SafetyAction action, DangerDialogRequest request);
}
