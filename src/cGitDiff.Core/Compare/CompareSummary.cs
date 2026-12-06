using cGitDiff.Core.Diff;
using cGitDiff.Core.Git;

namespace cGitDiff.Core.Compare;

/// <summary>The two sides resolved to commits, how many commits each side has the other lacks, and the commit they split from.</summary>
public sealed record CompareSummary(GitObjectId From, GitObjectId? To, GitObjectId? MergeBase, int LeftOnly, int RightOnly)
{
    public bool IsWorkingTree => To is null;

    /// <summary>The target of a file diff under the chosen dots; the files on disk when there is no second commit.</summary>
    public DiffTarget TargetFor(bool threeDot)
    {
        return To is { } to
            ? new DiffTarget.CommitRange(From.ToString(), to.ToString(), threeDot)
            : new DiffTarget.CommitVsWorkingTree(From.ToString());
    }
}
