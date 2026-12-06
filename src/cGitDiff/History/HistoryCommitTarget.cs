using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.History;

/// <summary>The commit an action works on, with what the action needs to know about the repository around it.</summary>
public sealed record HistoryCommitTarget(RepoContext Repo, GitObjectId Id, string Subject, bool IsMerge, HistoryRefIndex Refs, HistoryRemoteLink? Remote)
{
    private const int ShortLength = 7;

    public string ShortSha => Id.ToShortString(ShortLength);

    public string? CurrentBranch => Refs.HeadBranch;

    public bool IsHead => Id == Refs.HeadId;

    /// <summary>The name shown for the current branch in labels, HEAD when detached.</summary>
    public string BranchLabel => CurrentBranch ?? "HEAD";
}
