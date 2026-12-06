namespace cGitDiff.Core.Worktree;

/// <summary>A new worktree; Branch is the existing or new branch name and is null when detached, StartPoint is the commit to branch from.</summary>
public sealed record WorktreeAddRequest(string Path, WorktreeBranchMode BranchMode, string? Branch, string? StartPoint, bool Lock, string? LockReason);
