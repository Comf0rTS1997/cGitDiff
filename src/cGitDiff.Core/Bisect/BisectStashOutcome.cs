namespace cGitDiff.Core.Bisect;

/// <summary>What happened to the changes stashed when the bisect started.</summary>
public enum BisectStashOutcome
{
    /// <summary>Nothing was stashed.</summary>
    NotUsed,

    /// <summary>The changes are back in the working tree.</summary>
    Restored,

    /// <summary>Putting them back hit conflicts, so they stay in the stash list.</summary>
    KeptConflict,

    /// <summary>They could not be put back, so they stay in the stash list.</summary>
    KeptFailed,
}
