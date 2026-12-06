namespace cGitDiff.Tests.Support;

/// <summary>The 100,000-commit perf repository for the Global view, with two stashes, two extra worktrees and commits that live only in a reflog, with a HEAD reflog of at least 10,000 entries, cached under %TEMP%\cgitdiff-perf\huge-v2.</summary>
public sealed class HugeRepoFixture : PerfRepoFixture
{
    private const string FolderName = "huge-v2";
    private const int StashCount = 2;
    private const int LostChains = 6;

    public HugeRepoFixture()
        : base(new PerfRepoSpec(FolderName, LargeRepoOptions.Huge, StashCount, LostChains))
    {
    }
}
