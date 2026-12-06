namespace cGitDiff.Core.Sync;

/// <summary>Why a push was refused.</summary>
public enum SyncPushRejectionReason
{
    NonFastForward,
    StaleLease,
    HookDeclined,
    LfsLocked,
}
