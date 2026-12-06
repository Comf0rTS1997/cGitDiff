using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Operations;

/// <summary>A long or risky git operation for the runner: what to call it, what to run and what to refresh afterwards.</summary>
public sealed record OperationRequest<T>(string Label, Func<IProgress<GitProgress>, CancellationToken, Task<T>> Run, RepoChangeFlags Refresh)
{
    /// <summary>When git refuses because of local changes, offer to stash them, run again and restore them.</summary>
    public bool OfferAutostash { get; init; }

    /// <summary>The repository the operation works on; the runner uses the focused one at the start when this is left out.</summary>
    public RepoContext? Repo { get; init; }

    /// <summary>For background work such as auto-fetch: a failure or cancel is a toast, not a dialog.</summary>
    public bool Silent { get; init; }

    /// <summary>Called on the UI thread with the state the status bar shows, so the operation can turn its Cancel off for a step that cannot be stopped.</summary>
    public Action<OperationState>? Started { get; init; }

    /// <summary>The text of the toast after a Cancel, read once the operation has stopped; null or empty uses the generic text.</summary>
    public Func<string?>? CancelMessage { get; init; }
}
