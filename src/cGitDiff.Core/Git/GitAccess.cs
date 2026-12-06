namespace cGitDiff.Core.Git;

/// <summary>Whether a git command only reads the repository, may change it, or reads while rewriting the index.</summary>
public enum GitAccess
{
    Read,
    Write,

    /// <summary>A read that refreshes stat data in the index, such as a diff against the working tree, so it queues behind writes like a write.</summary>
    ReadRefreshingIndex,
}
