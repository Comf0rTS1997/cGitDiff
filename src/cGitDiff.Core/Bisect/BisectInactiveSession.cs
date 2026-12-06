using cGitDiff.Core.Git;

namespace cGitDiff.Core.Bisect;

/// <summary>A session that is never active, for hosts and tests that have no bisect.</summary>
public sealed class BisectInactiveSession : IBisectSession
{
    public event EventHandler? Changed
    {
        add
        {
        }

        remove
        {
        }
    }

    public bool IsActive => false;

    public GitObjectId TestCommit => GitObjectId.Empty;

    public bool IsInRange(GitObjectId id)
    {
        return false;
    }

    public BisectMark MarkOf(GitObjectId id)
    {
        return BisectMark.None;
    }
}
