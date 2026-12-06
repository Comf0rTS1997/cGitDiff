namespace cGitDiff.Core.Sync;

/// <summary>A pull stopped by Cancel before anything was merged; it says whether the fetch had already moved the upstream branch.</summary>
public sealed class SyncPullCancelledException : OperationCanceledException
{
    private const string NothingChangedText = "Pull cancelled. Nothing was fetched or merged.";
    private const string UpstreamMovedText = "Pull cancelled. The fetch had already updated the upstream branch, but nothing was merged.";

    public SyncPullCancelledException(bool upstreamMoved)
        : base(upstreamMoved ? UpstreamMovedText : NothingChangedText)
    {
        UpstreamMoved = upstreamMoved;
    }

    /// <summary>True when new commits reached the upstream branch before the cancel took effect; they are fetched but not merged.</summary>
    public bool UpstreamMoved { get; }
}
