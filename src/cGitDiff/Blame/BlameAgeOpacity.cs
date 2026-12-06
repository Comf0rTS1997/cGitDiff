using cGitDiff.Core.Blame;

namespace cGitDiff.Blame;

/// <summary>How opaque the accent is for each age step, newest first; the gutter bar and the legend both draw with these.</summary>
public static class BlameAgeOpacity
{
    private static readonly double[] StepValues = [1, 0.78, 0.58, 0.42, 0.28, 0.16];

    public static IReadOnlyList<double> Values { get; } = StepValues.Length == BlameAgeBuckets.BucketCount
        ? StepValues
        : throw new InvalidOperationException("The age opacities must have one value per age bucket.");
}
