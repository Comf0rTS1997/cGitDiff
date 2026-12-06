namespace cGitDiff.Core.Repo;

/// <summary>The coalesced set of changes a RepoWatcher saw during one debounce window.</summary>
public sealed class RepoChangedEventArgs : EventArgs
{
    public RepoChangedEventArgs(RepoChangeFlags flags)
    {
        Flags = flags;
    }

    public RepoChangeFlags Flags { get; }
}
