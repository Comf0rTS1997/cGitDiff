using cGitDiff.Core.Git;

namespace cGitDiff.Core.Bisect;

/// <summary>The read side of a bisect that History, Global and the shell use to tint and fade commits.</summary>
public interface IBisectSession
{
    bool IsActive { get; }

    /// <summary>The commit currently checked out for testing, or empty when there is none.</summary>
    GitObjectId TestCommit { get; }

    bool IsInRange(GitObjectId id);

    BisectMark MarkOf(GitObjectId id);

    /// <summary>Raised on any thread when the session starts, ends or changes marks.</summary>
    event EventHandler? Changed;
}
