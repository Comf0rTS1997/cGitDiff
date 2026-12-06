using cGitDiff.Core.Branch;
using cGitDiff.Core.Repo;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Branch;

public sealed class BranchServiceTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo origin = TempRepo.InitBare();
    private readonly TempRepo repo = TempRepo.Init();

    public BranchServiceTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.AddRemote("origin", origin);
        repo.Git("push", "-u", "origin", "main");
    }

    public void Dispose()
    {
        repo.Dispose();
        origin.Dispose();
    }

    [Fact]
    public async Task Create_does_not_track_the_start_point_by_default()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Branches.CreateAsync(context, "feature", "origin/main", BranchTrackMode.None, false, CancellationToken.None);

        Assert.Equal(string.Empty, repo.TryGit("config", "--get", "branch.feature.merge").StdoutText.Trim());
        Assert.Equal("main", repo.Git("branch", "--show-current"));
    }

    [Fact]
    public async Task Create_tracks_the_start_point_when_asked()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Branches.CreateAsync(context, "feature", "origin/main", BranchTrackMode.Track, false, CancellationToken.None);

        Assert.Equal("refs/heads/main", repo.Git("config", "--get", "branch.feature.merge"));
    }

    [Fact]
    public async Task Create_with_checkout_switches_to_the_new_branch()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Branches.CreateAsync(context, "feature", "main", BranchTrackMode.None, true, CancellationToken.None);

        Assert.Equal("feature", repo.Git("branch", "--show-current"));
    }

    [Fact]
    public async Task Create_refuses_a_name_that_looks_like_an_option()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(() => ops.Branches.CreateAsync(context, "-D", "main", BranchTrackMode.None, false, CancellationToken.None));

        Assert.Equal("main", repo.Git("branch", "--list", "main", "--format=%(refname:short)"));
    }

    [Fact]
    public async Task Checkout_switches_to_an_existing_branch()
    {
        repo.Branch("feature");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Branches.CheckoutAsync(context, "feature", CancellationToken.None);

        Assert.Equal("feature", repo.Git("branch", "--show-current"));
    }

    [Fact]
    public async Task Checkout_detached_leaves_head_on_the_commit_without_a_branch()
    {
        GitObjectId first = repo.Head;
        repo.CommitFile("a.txt", "two\n", "second");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Branches.CheckoutDetachedAsync(context, first.ToString(), CancellationToken.None);

        Assert.Equal(string.Empty, repo.Git("branch", "--show-current"));
        Assert.Equal(first, repo.Head);
    }

    [Fact]
    public async Task Checkout_and_track_creates_a_local_branch_that_follows_the_remote_one()
    {
        repo.Git("push", "origin", "main:refs/heads/feature");
        repo.Git("fetch", "origin");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Branches.CheckoutAndTrackAsync(context, "origin/feature", "feature", CancellationToken.None);

        Assert.Equal("feature", repo.Git("branch", "--show-current"));
        Assert.Equal("refs/heads/feature", repo.Git("config", "--get", "branch.feature.merge"));
        Assert.Equal("origin", repo.Git("config", "--get", "branch.feature.remote"));
    }

    [Fact]
    public async Task Rename_moves_the_branch_to_the_new_name()
    {
        repo.Branch("feature");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Branches.RenameAsync(context, "feature", "topic", CancellationToken.None);

        Assert.Equal("topic", repo.Git("branch", "--list", "topic", "--format=%(refname:short)"));
        Assert.Equal(string.Empty, repo.Git("branch", "--list", "feature", "--format=%(refname:short)"));
    }

    [Fact]
    public async Task Delete_removes_a_merged_branch()
    {
        repo.Branch("feature");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Branches.DeleteAsync(context, "feature", false, CancellationToken.None);

        Assert.Equal(string.Empty, repo.Git("branch", "--list", "feature", "--format=%(refname:short)"));
    }

    [Fact]
    public async Task Delete_of_an_unmerged_branch_is_refused_and_recognized_so_the_ui_can_offer_force()
    {
        repo.CheckoutNew("feature");
        repo.CommitFile("b.txt", "b\n", "feature work");
        repo.Checkout("main");
        RepoContext context = await ops.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(() => ops.Branches.DeleteAsync(context, "feature", false, CancellationToken.None));

        Assert.True(BranchDeleteFailure.IsNotFullyMerged(error));
        Assert.Equal("feature", repo.Git("branch", "--list", "feature", "--format=%(refname:short)"));
    }

    [Fact]
    public async Task Delete_with_force_removes_an_unmerged_branch()
    {
        repo.CheckoutNew("feature");
        repo.CommitFile("b.txt", "b\n", "feature work");
        repo.Checkout("main");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Branches.DeleteAsync(context, "feature", true, CancellationToken.None);

        Assert.Equal(string.Empty, repo.Git("branch", "--list", "feature", "--format=%(refname:short)"));
    }

    [Fact]
    public void A_refusal_that_is_not_about_merging_is_not_reported_as_unmerged()
    {
        var error = new GitError(["branch", "-d", "x"], 1, "error: branch 'x' not found.");

        Assert.False(BranchDeleteFailure.IsNotFullyMerged(error));
    }

    [Fact]
    public async Task Delete_remote_removes_the_branch_on_the_server()
    {
        repo.Git("push", "origin", "main:refs/heads/feature");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Branches.DeleteRemoteAsync(context, "origin", "feature", CancellationToken.None);

        Assert.Equal(string.Empty, origin.Git("branch", "--list", "feature"));
    }

    [Fact]
    public async Task Set_upstream_and_unset_upstream_change_the_tracking_branch()
    {
        repo.Branch("feature");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Branches.SetUpstreamAsync(context, "feature", "origin/main", CancellationToken.None);
        Assert.Equal("refs/heads/main", repo.Git("config", "--get", "branch.feature.merge"));

        await ops.Branches.UnsetUpstreamAsync(context, "feature", CancellationToken.None);
        Assert.Equal(string.Empty, repo.TryGit("config", "--get", "branch.feature.merge").StdoutText.Trim());
    }

    [Fact]
    public async Task Is_merged_tells_an_ancestor_branch_from_one_with_extra_commits()
    {
        repo.Branch("merged");
        repo.CheckoutNew("ahead");
        repo.CommitFile("b.txt", "b\n", "ahead work");
        repo.Checkout("main");
        RepoContext context = await ops.OpenAsync(repo);

        Assert.True(await ops.Branches.IsMergedAsync(context, "merged", "main", CancellationToken.None));
        Assert.False(await ops.Branches.IsMergedAsync(context, "ahead", "main", CancellationToken.None));
    }
}
