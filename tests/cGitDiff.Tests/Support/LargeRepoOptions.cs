namespace cGitDiff.Tests.Support;

/// <summary>The size and seed of a generated repository history.</summary>
public sealed record LargeRepoOptions(int Commits, int Seed, int LongLivedBranches, int KeptFeatureBranches, int TagInterval)
{
    private const int SmallSeed = 7;
    private const int SmallLongLived = 2;
    private const int SmallKept = 3;
    private const int SmallTagInterval = 50;

    public static LargeRepoOptions Perf { get; } = new(52_000, 20260211, 12, 40, 80);

    public static LargeRepoOptions Huge { get; } = new(104_000, 20261104, 24, 60, 80);

    public static LargeRepoOptions Small(int commits)
    {
        return new LargeRepoOptions(commits, SmallSeed, SmallLongLived, SmallKept, SmallTagInterval);
    }
}
