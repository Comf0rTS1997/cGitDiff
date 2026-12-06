using cGitDiff.Core.Git;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Repo;

/// <summary>The per-repository default branch setting, kept in the repository's own git config.</summary>
public sealed class RepoDefaultBranchSettingTests : IDisposable
{
    private const string Develop = "develop";

    private readonly TempRepo origin = TempRepo.Init();
    private readonly TempRepo clone;
    private readonly GitObjectId masterTip;
    private readonly GitObjectId developTip;

    public RepoDefaultBranchSettingTests()
    {
        origin.CommitFile("a.txt", "1", "root");
        origin.Git("branch", "-m", "main", "master");
        masterTip = origin.CommitFile("a.txt", "2", "release");
        origin.Git("checkout", "-q", "-b", Develop, "master~1");
        developTip = origin.CommitFile("d.txt", "1", "develop work");
        origin.Checkout("master");
        clone = TempRepo.CloneOf(origin);
    }

    public void Dispose()
    {
        clone.Dispose();
        origin.Dispose();
    }

    [Fact]
    public async Task Auto_follows_origin_head_which_points_at_master()
    {
        RepoRefs refs = await RefsAsync();

        Assert.Equal("refs/remotes/origin/master", refs.DefaultBranch);
        Assert.Equal(new RepoDefaultBranchChoice(null, "refs/remotes/origin/master", false), refs.DefaultBranchChoice);
        Assert.True(refs.DefaultBranchChoice.IsAuto);
    }

    [Theory]
    [InlineData(Develop)]
    [InlineData("origin/develop")]
    public async Task A_configured_branch_beats_origin_head_whether_it_is_named_short_or_with_its_remote(string name)
    {
        await new RepoDefaultBranchService(clone.Context.Clients).SetAsync(await ContextAsync(), name, CancellationToken.None);

        RepoRefs refs = await RefsAsync();

        Assert.Equal("refs/remotes/origin/develop", refs.DefaultBranch);
        Assert.Equal(new RepoDefaultBranchChoice(name, "refs/remotes/origin/develop", false), refs.DefaultBranchChoice);
        Assert.Equal(Develop, HistoryGlobalRefSetBuilder.DefaultBranchNameOf(refs));
        Assert.Equal(developTip, HistoryGlobalRefSetBuilder.DefaultTipOf(refs));
    }

    [Fact]
    public async Task The_setting_is_written_to_the_local_git_config_under_its_key()
    {
        await new RepoDefaultBranchService(clone.Context.Clients).SetAsync(await ContextAsync(), Develop, CancellationToken.None);

        Assert.Equal(Develop, clone.Git("config", "--local", "--get", RepoDefaultBranchService.ConfigKey).Trim());
    }

    [Fact]
    public async Task Resetting_goes_back_to_auto_and_removes_the_key()
    {
        RepoContext context = await ContextAsync();
        var service = new RepoDefaultBranchService(clone.Context.Clients);
        await service.SetAsync(context, Develop, CancellationToken.None);

        await service.ResetToAutoAsync(context, CancellationToken.None);
        await service.ResetToAutoAsync(context, CancellationToken.None);

        RepoRefs refs = await RefsAsync();
        Assert.Null(refs.ConfiguredDefaultBranch);
        Assert.Equal("refs/remotes/origin/master", refs.DefaultBranch);
        Assert.NotEqual(0, clone.TryGit("config", "--local", "--get", RepoDefaultBranchService.ConfigKey).ExitCode);
    }

    [Fact]
    public async Task A_configured_branch_that_is_gone_falls_back_to_auto_and_says_so()
    {
        await new RepoDefaultBranchService(clone.Context.Clients).SetAsync(await ContextAsync(), "retired", CancellationToken.None);

        RepoRefs refs = await RefsAsync();

        Assert.Equal("refs/remotes/origin/master", refs.DefaultBranch);
        Assert.Equal(new RepoDefaultBranchChoice("retired", "refs/remotes/origin/master", true), refs.DefaultBranchChoice);
        Assert.Equal("master", refs.DefaultBranchChoice.EffectiveName);
    }

    [Fact]
    public async Task A_blank_value_in_the_config_means_auto()
    {
        clone.Git("config", "--local", RepoDefaultBranchService.ConfigKey, string.Empty);

        RepoRefs refs = await RefsAsync();

        Assert.Null(refs.ConfiguredDefaultBranch);
        Assert.True(refs.DefaultBranchChoice.IsAuto);
    }

    [Fact]
    public async Task A_name_that_starts_with_a_dash_is_refused()
    {
        await Assert.ThrowsAsync<GitError>(async () => await new RepoDefaultBranchService(clone.Context.Clients).SetAsync(await ContextAsync(), "--unset", CancellationToken.None));
    }

    [Fact]
    public async Task A_configured_remote_branch_is_taken_exactly_while_auto_prefers_the_local_branch_of_the_same_name()
    {
        GitObjectId localAhead = clone.CommitFile("a.txt", "3", "local release work");
        RepoRefs auto = await RefsAsync();
        Assert.Equal(localAhead, HistoryGlobalRefSetBuilder.DefaultTipOf(auto));

        await new RepoDefaultBranchService(clone.Context.Clients).SetAsync(await ContextAsync(), "origin/master", CancellationToken.None);

        RepoRefs configured = await RefsAsync();
        Assert.Equal(masterTip, HistoryGlobalRefSetBuilder.DefaultTipOf(configured));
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
