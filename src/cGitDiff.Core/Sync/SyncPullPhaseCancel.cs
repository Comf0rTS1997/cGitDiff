namespace cGitDiff.Core.Sync;

/// <summary>Whether Cancel does anything in a phase of a pull, and what to tell the user when it does not.</summary>
public static class SyncPullPhaseCancel
{
    public const string IntegratingReason = "The fetched commits are being merged. Stopping git now could leave the repository locked, so this step always finishes.";

    public static bool CanCancel(this SyncPullPhase phase)
    {
        return phase == SyncPullPhase.Fetching;
    }

    /// <summary>The reason Cancel is off in this phase, or null while it works.</summary>
    public static string? CancelDisabledReason(this SyncPullPhase phase)
    {
        return phase.CanCancel() ? null : IntegratingReason;
    }
}
