using cGitDiff.Core.Repo;

namespace cGitDiff.Core.Lfs;

/// <summary>Raised after the lock list of a repository changed.</summary>
public sealed class LfsLocksChangedEventArgs : EventArgs
{
    public LfsLocksChangedEventArgs(RepoContext repo)
    {
        Repo = repo;
    }

    public RepoContext Repo { get; }
}
