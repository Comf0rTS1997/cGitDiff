namespace cGitDiff.Core.Status;

/// <summary>The branch header and every changed path of a worktree.</summary>
public sealed record StatusWorkingTree(StatusBranchHeader Header, StatusEntry[] Entries);
