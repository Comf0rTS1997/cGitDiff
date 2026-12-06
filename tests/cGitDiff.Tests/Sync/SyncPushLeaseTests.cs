using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;

namespace cGitDiff.Tests.Sync;

public sealed class SyncPushLeaseTests : SyncRemoteFixture
{
    private static readonly SyncPushRequest ForceMain = new("origin", "main", false, true, false);

    [Fact]
    public async Task Force_with_lease_refuses_when_a_fetch_brought_in_a_commit_that_was_never_integrated()
    {
        GitObjectId theirs = TeammatePushes("theirs.txt");
        Repo.Git("fetch", "origin");
        Repo.Git("commit", "--amend", "-m", "mine, reworded");
        RepoContext context = await Ops.OpenAsync(Repo);

        GitError error = await Assert.ThrowsAsync<GitError>(() => Ops.Sync.PushAsync(context, ForceMain, null, CancellationToken.None));

        Assert.Contains("remote ref updated since checkout", error.Stderr);
        Assert.True(SyncPushRejection.TryParse(error, out SyncPushRejection? rejection));
        Assert.Equal(SyncPushRejectionReason.StaleLease, rejection.Reason);
        Assert.Equal(theirs.ToString(), Origin.Git("rev-parse", "main"));
    }

    [Fact]
    public async Task Force_with_lease_works_again_once_the_teammates_commit_is_part_of_the_branch()
    {
        TeammatePushes("theirs.txt");
        Repo.Git("fetch", "origin");
        Repo.Git("rebase", "origin/main");
        Repo.Git("commit", "--amend", "--allow-empty", "-m", "mine, reworded");
        RepoContext context = await Ops.OpenAsync(Repo);

        await Ops.Sync.PushAsync(context, ForceMain, null, CancellationToken.None);

        Assert.Equal(Repo.Head.ToString(), Origin.Git("rev-parse", "main"));
    }

    [Fact]
    public async Task Force_with_lease_after_a_pull_still_pushes_an_amended_commit_of_your_own()
    {
        TeammatePushes("theirs.txt");
        RepoContext context = await Ops.OpenAsync(Repo);
        await Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, false), null, CancellationToken.None);
        Repo.CommitFile("mine.txt", "mine\n", "my work");
        Repo.Git("commit", "--amend", "-m", "my work, reworded");

        await Ops.Sync.PushAsync(context, ForceMain, null, CancellationToken.None);

        Assert.Equal(Repo.Head.ToString(), Origin.Git("rev-parse", "main"));
    }

    [Fact]
    public async Task Force_with_lease_on_a_branch_the_remote_does_not_have_creates_it()
    {
        Repo.CheckoutNew("feature");
        Repo.CommitFile("b.txt", "b\n", "feature work");
        RepoContext context = await Ops.OpenAsync(Repo);

        await Ops.Sync.PushAsync(context, new SyncPushRequest("origin", "feature", false, true, false), null, CancellationToken.None);

        Assert.Equal(Repo.Head.ToString(), Origin.Git("rev-parse", "feature"));
    }

    [Fact]
    public async Task Force_with_lease_on_a_branch_that_exists_remotely_but_was_never_fetched_is_refused()
    {
        Repo.CheckoutNew("feature");
        Repo.CommitFile("b.txt", "b\n", "feature work");
        using (TempRepo other = TempRepo.CloneOf(Origin))
        {
            other.CheckoutNew("feature");
            other.CommitFile("c.txt", "c\n", "teammate's feature work");
            other.Git("push", "origin", "feature");
        }

        RepoContext context = await Ops.OpenAsync(Repo);

        await Assert.ThrowsAsync<GitError>(
            () => Ops.Sync.PushAsync(context, new SyncPushRequest("origin", "feature", false, true, false), null, CancellationToken.None));

        Assert.NotEqual(Repo.Head.ToString(), Origin.Git("rev-parse", "feature"));
    }

    [Fact]
    public void A_rejection_because_the_remote_changed_since_checkout_counts_as_a_stale_lease()
    {
        const string stderr = " ! [rejected]        main -> main (remote ref updated since checkout)\nerror: failed to push some refs to 'origin'";

        SyncPushRejection? rejection = SyncPushRejectionParser.Parse(stderr);

        Assert.Equal(SyncPushRejectionReason.StaleLease, rejection?.Reason);
    }
}
