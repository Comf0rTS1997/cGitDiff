namespace cGitDiff.Safety;

/// <summary>The destructive actions that ask first; all but HardReset have a confirm toggle in Safety settings.</summary>
public enum SafetyAction
{
    Discard,
    Clean,
    DeleteBranch,
    DeleteRemoteRef,
    ForcePush,
    DropStash,
    HardReset,
}
