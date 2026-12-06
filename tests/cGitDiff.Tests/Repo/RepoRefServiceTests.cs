using cGitDiff.Core.Repo;

namespace cGitDiff.Tests.Repo;

public sealed class RepoRefServiceTests : IDisposable
{
    private readonly GitTestContext context = GitTestContext.Shared;
    private readonly IRepoRefService service;
    private readonly TempRepo origin = TempRepo.InitBare();
    private readonly TempRepo repo = TempRepo.Init();

    public RepoRefServiceTests()
    {
        service = new RepoRefService(context.Clients);
        repo.CommitFile("a.txt", "one\n", "first");
        repo.AddRemote("origin", origin);
    }

    public void Dispose()
    {
        repo.Dispose();
        origin.Dispose();
    }

    [Fact]
    public async Task Lists_local_branches_remote_branches_and_marks_the_current_one()
    {
        repo.Branch("feature");
        repo.Git("push", "-u", "origin", "main", "feature");

        RepoRefs refs = await GetAsync(repo);

        Assert.Equal(["feature", "main"], refs.Branches.Select(b => b.Name).Order().ToArray());
        Assert.Equal("main", Assert.Single(refs.Branches, b => b.IsCurrent).Name);
        Assert.Equal(["origin/feature", "origin/main"], refs.RemoteBranches.Select(b => b.Name).Order().ToArray());
        Assert.All(refs.RemoteBranches, b => Assert.Equal("origin", b.Remote));
        Assert.Equal("main", Assert.Single(refs.RemoteBranches, b => b.Name == "origin/main").BranchName);
        Assert.Equal(repo.Head, refs.Branches.Single(b => b.Name == "main").Id);
    }

    [Fact]
    public async Task Reports_the_upstream_name_and_zero_distance_when_in_sync()
    {
        repo.Git("push", "-u", "origin", "main");

        LocalBranchInfo main = (await GetAsync(repo)).Branches.Single();

        Assert.Equal("origin/main", main.Upstream);
        Assert.True(main.HasUpstream);
        Assert.Equal(0, main.Ahead);
        Assert.Equal(0, main.Behind);
        Assert.False(main.UpstreamGone);
    }

    [Fact]
    public async Task Reports_branches_without_an_upstream_as_having_none()
    {
        LocalBranchInfo main = (await GetAsync(repo)).Branches.Single();

        Assert.Null(main.Upstream);
        Assert.False(main.HasUpstream);
    }

    [Fact]
    public async Task Counts_commits_ahead_and_behind_the_upstream()
    {
        repo.Git("push", "-u", "origin", "main");
        using TempRepo other = TempRepo.CloneOf(origin);
        other.CommitFile("b.txt", "b\n", "from other");
        other.CommitFile("c.txt", "c\n", "from other again");
        other.Git("push", "origin", "main");
        repo.CommitFile("d.txt", "d\n", "local only");
        repo.Git("fetch", "origin");

        LocalBranchInfo main = (await GetAsync(repo)).Branches.Single();

        Assert.Equal(1, main.Ahead);
        Assert.Equal(2, main.Behind);
    }

    [Fact]
    public async Task Marks_an_upstream_that_was_deleted_on_the_remote_as_gone()
    {
        repo.Branch("feature");
        repo.Git("push", "-u", "origin", "main", "feature");
        origin.Git("branch", "-D", "feature");
        repo.Git("fetch", "--prune", "origin");

        RepoRefs refs = await GetAsync(repo);

        LocalBranchInfo feature = refs.Branches.Single(b => b.Name == "feature");
        Assert.True(feature.UpstreamGone);
        Assert.Equal("origin/feature", feature.Upstream);
        Assert.False(refs.Branches.Single(b => b.Name == "main").UpstreamGone);
    }

    [Fact]
    public async Task Lists_tags_and_peels_annotated_ones_to_their_commit()
    {
        repo.Tag("light");
        repo.AnnotatedTag("annotated", "release notes");

        RepoRefs refs = await GetAsync(repo);

        TagInfo light = refs.Tags.Single(t => t.Name == "light");
        TagInfo annotated = refs.Tags.Single(t => t.Name == "annotated");
        Assert.False(light.IsAnnotated);
        Assert.Equal(light.Id, light.CommitId);
        Assert.Equal(repo.Head, light.CommitId);
        Assert.True(annotated.IsAnnotated);
        Assert.NotEqual(annotated.Id, annotated.CommitId);
        Assert.Equal(repo.Head, annotated.CommitId);
        Assert.Equal("release notes", annotated.Subject);
        Assert.Equal("refs/tags/annotated", annotated.FullName);
    }

    [Fact]
    public async Task Reports_the_worktree_where_a_branch_is_checked_out()
    {
        repo.AddWorktree("linked", "side", true);

        RepoRefs refs = await GetAsync(repo);

        string? linked = refs.Branches.Single(b => b.Name == "side").WorktreePath;
        Assert.NotNull(linked);
        Assert.Equal(Path.GetFullPath(repo.WorktreePath("linked")), Path.GetFullPath(linked!), ignoreCase: true);
        Assert.NotNull(refs.Branches.Single(b => b.Name == "main").WorktreePath);
    }

    [Fact]
    public async Task The_default_branch_follows_origin_HEAD_when_it_exists()
    {
        repo.Git("push", "-u", "origin", "main");
        using TempRepo cloned = TempRepo.CloneOf(origin);

        RepoRefs refs = await GetAsync(cloned);

        Assert.Equal("refs/remotes/origin/main", refs.DefaultBranch);
        Assert.DoesNotContain(refs.RemoteBranches, b => b.Name == "origin/HEAD");
    }

    [Fact]
    public async Task The_default_branch_falls_back_to_develop_then_main_then_master_then_none()
    {
        repo.Branch("develop");
        Assert.Equal("refs/heads/develop", (await GetAsync(repo)).DefaultBranch);

        repo.Git("branch", "-D", "develop");
        Assert.Equal("refs/heads/main", (await GetAsync(repo)).DefaultBranch);

        repo.Git("branch", "-m", "main", "master");
        Assert.Equal("refs/heads/master", (await GetAsync(repo)).DefaultBranch);

        repo.Git("branch", "-m", "master", "trunk");
        Assert.Null((await GetAsync(repo)).DefaultBranch);
    }

    [Fact]
    public async Task Head_is_the_current_branch_with_its_commit()
    {
        RepoRefs refs = await GetAsync(repo);

        Assert.Equal("main", refs.Head.BranchName);
        Assert.False(refs.Head.IsDetached);
        Assert.Equal(repo.Head, refs.Head.Id);
    }

    [Fact]
    public async Task Head_is_detached_with_the_commit_id_after_a_detached_checkout()
    {
        repo.CheckoutDetached("HEAD");

        RepoRefs refs = await GetAsync(repo);

        Assert.True(refs.Head.IsDetached);
        Assert.Null(refs.Head.BranchName);
        Assert.Equal(repo.Head, refs.Head.Id);
        Assert.DoesNotContain(refs.Branches, b => b.IsCurrent);
    }

    [Fact]
    public async Task An_unborn_branch_has_a_name_but_no_commit()
    {
        using TempRepo empty = TempRepo.Init();

        RepoRefs refs = await GetAsync(empty);

        Assert.Equal("main", refs.Head.BranchName);
        Assert.True(refs.Head.Id.IsEmpty);
        Assert.Empty(refs.Branches);
    }

    [Fact]
    public async Task Branch_and_commit_dates_come_from_the_commit()
    {
        RepoRefs refs = await GetAsync(repo);

        DateTimeOffset expected = DateTimeOffset.Parse("2024-01-01T00:01:00+00:00");
        Assert.Equal(expected, refs.Branches.Single().CommitterDate);
    }

    private async Task<RepoRefs> GetAsync(TempRepo target)
    {
        RepoContext opened = await context.OpenAsync(target.Path);
        return await service.GetRefsAsync(opened, CancellationToken.None);
    }
}
