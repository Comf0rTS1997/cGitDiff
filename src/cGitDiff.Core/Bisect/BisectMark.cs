namespace cGitDiff.Core.Bisect;

/// <summary>What a bisect session knows about one commit.</summary>
public enum BisectMark
{
    None,
    Good,
    Bad,
    Skipped,
    Testing,
    FirstBad,
}
