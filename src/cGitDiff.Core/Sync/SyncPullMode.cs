namespace cGitDiff.Core.Sync;

/// <summary>How a pull integrates the upstream branch.</summary>
public enum SyncPullMode
{
    Merge,
    Rebase,
    FfOnly,
}
