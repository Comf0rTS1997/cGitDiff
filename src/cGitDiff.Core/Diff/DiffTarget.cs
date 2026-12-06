using cGitDiff.Core.Git;

namespace cGitDiff.Core.Diff;

/// <summary>Which two sides a diff compares; a closed set of cases.</summary>
public abstract record DiffTarget
{
    private DiffTarget()
    {
    }

    /// <summary>Unstaged changes: the working tree against the index.</summary>
    public sealed record WorkingTreeVsIndex : DiffTarget;

    /// <summary>Staged changes: the index against HEAD.</summary>
    public sealed record IndexVsHead : DiffTarget;

    /// <summary>A commit against its first parent, or against the empty tree for a root commit.</summary>
    public sealed record CommitVsFirstParent(GitObjectId Id) : DiffTarget;

    /// <summary>A merge commit against its n-th parent (1-based).</summary>
    public sealed record CommitVsParent(GitObjectId Id, int ParentNumber) : DiffTarget;

    /// <summary>Two revisions; ThreeDot compares from their merge base (A...B), otherwise A to B directly (A..B).</summary>
    public sealed record CommitRange(string From, string To, bool ThreeDot) : DiffTarget;

    /// <summary>A revision against the working tree on disk.</summary>
    public sealed record CommitVsWorkingTree(string Rev) : DiffTarget;

    /// <summary>The changes a stash entry holds, against the commit it was made on; the index shifts when another stash is made, so prefer StashCommit.</summary>
    public sealed record StashChanges(int Index) : DiffTarget;

    /// <summary>The changes of the stash with this commit id, against the commit it was made on; the id stays the same however the stash list moves.</summary>
    public sealed record StashCommit(GitObjectId Id) : DiffTarget;

    /// <summary>The untracked files a stash holds, which sit in its third parent as new files; the services pick this for a stash path that only exists there.</summary>
    internal sealed record StashUntracked(GitObjectId Id) : DiffTarget;
}
