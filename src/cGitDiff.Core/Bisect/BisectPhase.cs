namespace cGitDiff.Core.Bisect;

/// <summary>Where a running bisect stands.</summary>
public enum BisectPhase
{
    /// <summary>A commit is checked out and waits for a verdict.</summary>
    Testing,

    /// <summary>The bad commit is the first bad one.</summary>
    FirstBadFound,

    /// <summary>Only skipped commits are left, so the first bad one is one of them or the bad commit.</summary>
    SkippedOnly,
}
