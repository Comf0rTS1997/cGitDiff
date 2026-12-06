using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;

namespace cGitDiff.Menus;

/// <summary>What a commit menu was opened on: the selected commits in selection order, and the checked-out commit.</summary>
public sealed record MenuCommitContext(RepoContext Repo, IReadOnlyList<GitObjectId> SelectedCommits, GitObjectId? Head)
{
    /// <summary>False only for a commit known not to be an ancestor of HEAD; null when the host cannot tell, so a contributor offers its item and checks again on click.</summary>
    public Func<GitObjectId, bool>? IsAncestorOfHead { get; init; }
}
