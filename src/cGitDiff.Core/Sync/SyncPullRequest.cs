namespace cGitDiff.Core.Sync;

/// <summary>Pulls the upstream of the current branch.</summary>
public sealed record SyncPullRequest(SyncPullMode Mode, bool Prune)
{
    /// <summary>Told which step runs, so a Cancel button can turn off for the step that cannot be cancelled.</summary>
    public IProgress<SyncPullPhase>? Phases { get; init; }
}
