using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Repo;

/// <summary>The branch Auto would pick is reported next to the configured one, so the settings box can name it.</summary>
public sealed class RepoAutoDefaultBranchTests : IDisposable
{
    private const string Develop = "develop";

    private readonly TempRepo origin = TempRepo.Init();
    private readonly TempRepo clone;

    public RepoAutoDefaultBranchTests()
    {
        origin.CommitFile("a.txt", "1", "root");
        origin.Git("branch", "-m", "main", "master");
        origin.CommitFile("a.txt", "2", "release");
        origin.Git("checkout", "-q", "-b", Develop, "master~1");
        origin.CommitFile("d.txt", "1", "develop work");
        origin.Checkout("master");
        clone = TempRepo.CloneOf(origin);
    }

    public void Dispose()
    {
        clone.Dispose();
        origin.Dispose();
    }

    [Fact]
    public async Task Auto_is_the_default_branch_while_nothing_is_configured()
    {
        RepoRefs refs = await RefsAsync();

        Assert.Equal("refs/remotes/origin/master", refs.AutoDefaultBranch);
        Assert.Equal(refs.DefaultBranch, refs.AutoDefaultBranch);
    }

    [Fact]
    public async Task Auto_stays_the_remote_head_branch_while_a_configured_branch_decides_the_default()
    {
        await new RepoDefaultBranchService(clone.Context.Clients).SetAsync(await ContextAsync(), Develop, CancellationToken.None);

        RepoRefs refs = await RefsAsync();

        Assert.Equal("refs/remotes/origin/develop", refs.DefaultBranch);
        Assert.Equal("refs/remotes/origin/master", refs.AutoDefaultBranch);
    }

    [Fact]
    public async Task Auto_ignores_a_configured_branch_that_is_gone()
    {
        await new RepoDefaultBranchService(clone.Context.Clients).SetAsync(await ContextAsync(), "retired", CancellationToken.None);

        RepoRefs refs = await RefsAsync();

        Assert.Equal("refs/remotes/origin/master", refs.DefaultBranch);
        Assert.Equal("refs/remotes/origin/master", refs.AutoDefaultBranch);
    }

    private async Task<RepoContext> ContextAsync()
    {
        return await clone.Context.OpenAsync(clone.Path);
    }

    private async Task<RepoRefs> RefsAsync()
    {
        return await new RepoRefService(clone.Context.Clients).GetRefsAsync(await ContextAsync(), CancellationToken.None);
    }
}
