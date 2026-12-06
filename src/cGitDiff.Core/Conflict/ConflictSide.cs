namespace cGitDiff.Core.Conflict;

/// <summary>One side of a merge; during a rebase Ours is the branch being rebased onto.</summary>
public enum ConflictSide
{
    Ours,
    Theirs,
}
