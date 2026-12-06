using cGitDiff.Core.Git;

namespace cGitDiff.Core.Bisect;

/// <summary>The bisect one window shows; the app feeds it the state it reads, and History and Global tint their commits from it.</summary>
public sealed class BisectSession : IBisectSession
{
    private BisectState? current;

    public event EventHandler? Changed;

    public BisectState? State => Volatile.Read(ref current);

    public bool IsActive => State is not null;

    public GitObjectId TestCommit => State?.Test ?? GitObjectId.Empty;

    public bool IsInRange(GitObjectId id)
    {
        return State is { } state && state.Candidates.Contains(id);
    }

    public BisectMark MarkOf(GitObjectId id)
    {
        return State?.MarkOf(id) ?? BisectMark.None;
    }

    /// <summary>Replaces the state, or clears it with null; Changed is raised only when something a viewer shows is different.</summary>
    public void Apply(BisectState? state)
    {
        BisectState? previous = Interlocked.Exchange(ref current, state);

        if (state is null ? previous is null : state.IsSameAs(previous))
        {
            return;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
