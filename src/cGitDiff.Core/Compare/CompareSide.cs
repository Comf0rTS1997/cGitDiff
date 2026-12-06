namespace cGitDiff.Core.Compare;

/// <summary>Which commit list of a comparison: the commits only the first ref has, or only the second.</summary>
public enum CompareSide
{
    LeftOnly,
    RightOnly,
}
