namespace cGitDiff.Core.Undo;

/// <summary>The operation an undo plan reverses.</summary>
public enum UndoKind
{
    Commit,
    Amend,
    Reset,
    Merge,
    Rebase,
    BranchDelete,
}
