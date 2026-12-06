namespace cGitDiff.Bisect;

/// <summary>Which role a commit plays in the strip and the start dialog; the templates colour it.</summary>
public enum BisectChipKind
{
    Good,
    Test,
    Bad,
    FirstBad,
}
