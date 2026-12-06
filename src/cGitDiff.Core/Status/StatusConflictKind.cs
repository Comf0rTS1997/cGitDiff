namespace cGitDiff.Core.Status;

/// <summary>Which two-letter unmerged state git reports for a conflicted path.</summary>
public enum StatusConflictKind
{
    None,
    BothModified,
    BothAdded,
    BothDeleted,
    AddedByUs,
    AddedByThem,
    DeletedByUs,
    DeletedByThem,
}
