namespace cGitDiff.Core.Submodule;

/// <summary>How a submodule's checkout relates to what the superproject records.</summary>
public enum SubmoduleState
{
    NotInitialized,
    UpToDate,

    /// <summary>The checked-out commit differs from the one the superproject records.</summary>
    ModifiedCommit,

    Conflicted,
}
