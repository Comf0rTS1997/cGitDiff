namespace cGitDiff.Core.Merge;

/// <summary>How a merge is recorded.</summary>
public enum MergeMode
{
    Ff,
    NoFf,
    Squash,
    FfOnly,
}
