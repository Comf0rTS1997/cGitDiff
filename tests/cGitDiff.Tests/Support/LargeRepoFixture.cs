namespace cGitDiff.Tests.Support;

/// <summary>The 50,000-commit perf repository with one stash and two extra worktrees, with a HEAD reflog of at least 10,000 entries, cached under %TEMP%\cgitdiff-perf\large-v2.</summary>
public sealed class LargeRepoFixture : PerfRepoFixture
{
    private const string FolderName = "large-v2";
    private const int StashCount = 1;
    private const int NoLostChains = 0;

    public LargeRepoFixture()
        : base(new PerfRepoSpec(FolderName, LargeRepoOptions.Perf, StashCount, NoLostChains))
    {
    }
}
