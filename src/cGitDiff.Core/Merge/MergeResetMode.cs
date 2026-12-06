namespace cGitDiff.Core.Merge;

/// <summary>How far a reset rewinds; Hard discards working tree changes.</summary>
public enum MergeResetMode
{
    Soft,
    Mixed,
    Hard,
}
