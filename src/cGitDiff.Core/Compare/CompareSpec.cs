namespace cGitDiff.Core.Compare;

/// <summary>What to compare: From against To, or From against the files on disk when To is null; ThreeDot compares from the merge base (A...B), otherwise tree to tree (A..B).</summary>
public sealed record CompareSpec(string From, string? To, bool ThreeDot)
{
    public bool IsWorkingTree => To is null;

    public CompareSpec WithThreeDot(bool threeDot)
    {
        return this with { ThreeDot = threeDot };
    }
}
