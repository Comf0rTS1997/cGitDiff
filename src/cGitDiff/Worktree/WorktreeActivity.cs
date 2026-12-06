using cGitDiff.Core.Repo;

namespace cGitDiff.Worktree;

/// <summary>What one worktree is doing: how many files changed, what it is in the middle of, or why that could not be read.</summary>
public sealed record WorktreeActivity(int ChangeCount, RepoStateKind State, string? Failure)
{
    /// <summary>True when there is work in the worktree that must not be forgotten behind a switch.</summary>
    public bool IsBusy => ChangeCount > 0 || State != RepoStateKind.None;
}
