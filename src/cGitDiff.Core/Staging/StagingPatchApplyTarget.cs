namespace cGitDiff.Core.Staging;

/// <summary>Where a patch is applied: the index (`apply --cached`) or the working tree (`apply`).</summary>
public enum StagingPatchApplyTarget
{
    Index,
    WorkingTree,
}
