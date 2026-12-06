namespace cGitDiff.Core.Sync;

/// <summary>The step of a pull that is running; only the fetch can be cancelled.</summary>
public enum SyncPullPhase
{
    Fetching,
    Integrating,
}
