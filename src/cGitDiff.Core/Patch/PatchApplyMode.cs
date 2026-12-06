namespace cGitDiff.Core.Patch;

/// <summary>Where a patch file lands.</summary>
public enum PatchApplyMode
{
    /// <summary>git apply: the working tree only.</summary>
    WorkingTree,

    /// <summary>git apply --index: the working tree and the index.</summary>
    WorkingTreeAndIndex,

    /// <summary>git am: one commit per patch, with the author and message from the mail.</summary>
    Commit,
}
