using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Perf;

/// <summary>The shared perf repositories carry a real HEAD reflog, so a reflog page is never measured on a handful of entries.</summary>
[Collection(PerfCollection.Name)]
[Trait("Category", "Perf")]
public sealed class PerfFixtureReflogTests
{
    private readonly LargeRepoFixture large;
    private readonly HugeRepoFixture huge;

    public PerfFixtureReflogTests(LargeRepoFixture large, HugeRepoFixture huge)
    {
        this.large = large;
        this.huge = huge;
    }

    [Fact]
    public async Task The_large_fixture_holds_at_least_the_minimum_of_head_reflog_entries()
    {
        await AssertReflogIsLongAsync(large);
    }

    [Fact]
    public async Task The_huge_fixture_holds_at_least_the_minimum_of_head_reflog_entries()
    {
        await AssertReflogIsLongAsync(huge);
    }

    [Fact]
    public async Task A_reflog_page_far_from_the_top_is_still_there_and_the_log_ends_on_the_tip()
    {
        RepoContext repo = await large.OpenAsync();
        string lastPage = await ReflogAsync(repo, $"--skip={PerfRepoFixture.MinimumHeadReflogEntries - 1}");
        string newest = await ReflogAsync(repo, "--max-count=1");

        Assert.NotEmpty(lastPage.Trim());
        Assert.Equal((await GitAsync(repo, "rev-parse", "HEAD")).Trim(), newest.Trim());
    }

    private static async Task AssertReflogIsLongAsync(PerfRepoFixture fixture)
    {
        RepoContext repo = await fixture.OpenAsync();

        string all = await ReflogAsync(repo, "--max-count=100000");

        Assert.True(all.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length >= PerfRepoFixture.MinimumHeadReflogEntries);
    }

    private static Task<string> ReflogAsync(RepoContext repo, string limit)
    {
        return GitAsync(repo, "reflog", "show", "--format=%H", limit, "HEAD");
    }

    private static async Task<string> GitAsync(RepoContext repo, params string[] args)
    {
        GitResult result = await GitTestContext.Shared.Clients.For(repo).RunAsync(repo.ReadRequest(args), CancellationToken.None);
        return result.StdoutText;
    }
}
