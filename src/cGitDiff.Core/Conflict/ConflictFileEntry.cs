using cGitDiff.Core.Status;

namespace cGitDiff.Core.Conflict;

/// <summary>One unmerged path and the way it is in conflict; a submodule is resolved by picking a commit, not by merging text.</summary>
public sealed record ConflictFileEntry(string Path, StatusConflictKind Kind, bool IsSubmodule)
{
    /// <summary>True when both sides have content, so the three-way editor applies.</summary>
    public bool IsContentConflict => Kind is StatusConflictKind.BothModified or StatusConflictKind.BothAdded;
}
