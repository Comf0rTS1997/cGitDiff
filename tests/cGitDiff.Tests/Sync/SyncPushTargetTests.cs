using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;

namespace cGitDiff.Tests.Sync;

public sealed class SyncPushTargetTests : SyncRemoteFixture
{
    [Fact]
    public async Task Push_with_a_destination_updates_that_remote_branch_and_not_a_same_named_one()
    {
        Repo.CheckoutNew("fix");
        GitObjectId fixTip = Repo.CommitFile("b.txt", "b\n", "fix work");
        RepoContext context = await Ops.OpenAsync(Repo);
        var request = new SyncPushRequest("origin", "fix", false, false, false) { Destination = "main" };

        await Ops.Sync.PushAsync(context, request, null, CancellationToken.None);

        Assert.Equal(fixTip.ToString(), Origin.Git("rev-parse", "main"));
        Assert.Equal(string.Empty, Origin.Git("branch", "--list", "fix"));
        Assert.Equal(fixTip.ToString(), Repo.Git("rev-parse", "origin/main"));
    }

    [Fact]
    public async Task Push_with_a_destination_and_set_upstream_tracks_the_destination()
    {
        Repo.CheckoutNew("fix");
        Repo.CommitFile("b.txt", "b\n", "fix work");
        RepoContext context = await Ops.OpenAsync(Repo);
        var request = new SyncPushRequest("origin", "fix", true, false, false) { Destination = "published" };

        await Ops.Sync.PushAsync(context, request, null, CancellationToken.None);

        Assert.Equal("refs/heads/published", Repo.Git("config", "--get", "branch.fix.merge"));
    }

    [Fact]
    public async Task A_force_lease_with_a_destination_is_checked_against_the_destination_branch()
    {
        Repo.Git("checkout", "-b", "fix", "--no-track", "origin/main");
        TeammatePushes("theirs.txt");
        Repo.CommitFile("b.txt", "b\n", "fix work");
        RepoContext context = await Ops.OpenAsync(Repo);
        var request = new SyncPushRequest("origin", "fix", false, true, false) { Destination = "main" };

        GitError error = await Assert.ThrowsAsync<GitError>(() => Ops.Sync.PushAsync(context, request, null, CancellationToken.None));

        Assert.True(SyncPushRejection.TryParse(error, out SyncPushRejection? rejection));
        Assert.Equal(SyncPushRejectionReason.StaleLease, rejection.Reason);
    }

    [Fact]
    public async Task A_destination_that_looks_like_an_option_is_refused()
    {
        RepoContext context = await Ops.OpenAsync(Repo);
        var request = new SyncPushRequest("origin", "main", false, false, false) { Destination = "--delete" };

        await Assert.ThrowsAsync<GitError>(() => Ops.Sync.PushAsync(context, request, null, CancellationToken.None));
    }

    [Fact]
    public async Task Pushing_only_the_tags_leaves_the_branch_unpublished_and_untracked()
    {
        Repo.CheckoutNew("unpublished");
        Repo.CommitFile("b.txt", "b\n", "local work");
        Repo.Tag("v1");
        RepoContext context = await Ops.OpenAsync(Repo);

        await Ops.Sync.PushAsync(context, SyncPushRequest.ForTags("origin"), null, CancellationToken.None);

        Assert.Equal("v1", Origin.Git("tag", "--list"));
        Assert.Equal(string.Empty, Origin.Git("branch", "--list", "unpublished"));
        Assert.Equal(string.Empty, Repo.TryGit("config", "--get", "branch.unpublished.merge").StdoutText.Trim());
    }

    [Fact]
    public async Task Pushing_only_the_tags_works_on_a_branch_that_diverged_from_its_upstream()
    {
        TeammatePushes("theirs.txt");
        Repo.CommitFile("c.txt", "c\n", "mine");
        Repo.Tag("v1");
        RepoContext context = await Ops.OpenAsync(Repo);

        await Ops.Sync.PushAsync(context, SyncPushRequest.ForTags("origin"), null, CancellationToken.None);

        Assert.Equal("v1", Origin.Git("tag", "--list"));
    }

    [Fact]
    public async Task A_tags_only_push_cannot_also_force_or_set_an_upstream()
    {
        RepoContext context = await Ops.OpenAsync(Repo);
        SyncPushRequest forced = SyncPushRequest.ForTags("origin") with { ForceWithLease = true };
        SyncPushRequest upstream = SyncPushRequest.ForTags("origin") with { SetUpstream = true };

        await Assert.ThrowsAsync<GitError>(() => Ops.Sync.PushAsync(context, forced, null, CancellationToken.None));
        await Assert.ThrowsAsync<GitError>(() => Ops.Sync.PushAsync(context, upstream, null, CancellationToken.None));
    }
}
