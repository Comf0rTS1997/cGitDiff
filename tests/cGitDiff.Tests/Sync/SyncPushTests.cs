using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Sync;

public sealed class SyncPushTests : IDisposable
{
    private const string HookShebang = "#!/bin/sh\n";

    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo origin = TempRepo.InitBare();
    private readonly TempRepo repo = TempRepo.Init();

    public SyncPushTests()
    {
        repo.CommitFile("a.txt", "one\n", "first");
        repo.AddRemote("origin", origin);
    }

    public void Dispose()
    {
        repo.Dispose();
        origin.Dispose();
    }

    [Fact]
    public async Task Push_with_set_upstream_publishes_the_branch_and_tracks_it()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Sync.PushAsync(context, new SyncPushRequest("origin", "main", true, false, false), null, CancellationToken.None);

        Assert.Equal(repo.Head.ToString(), origin.Git("rev-parse", "main"));
        Assert.Equal("refs/heads/main", repo.Git("config", "--get", "branch.main.merge"));
    }

    [Fact]
    public async Task Push_sends_a_branch_that_is_not_checked_out()
    {
        repo.CheckoutNew("feature");
        GitObjectId featureTip = repo.CommitFile("b.txt", "b\n", "feature work");
        repo.Checkout("main");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Sync.PushAsync(context, new SyncPushRequest("origin", "feature", false, false, false), null, CancellationToken.None);

        Assert.Equal(featureTip.ToString(), origin.Git("rev-parse", "feature"));
        Assert.Equal(string.Empty, origin.Git("branch", "--list", "main"));
    }

    [Fact]
    public async Task Push_without_the_set_upstream_flag_leaves_the_branch_untracked()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Sync.PushAsync(context, new SyncPushRequest("origin", "main", false, false, false), null, CancellationToken.None);

        Assert.Equal(string.Empty, repo.TryGit("config", "--get", "branch.main.merge").StdoutText.Trim());
    }

    [Fact]
    public async Task Push_that_is_not_a_fast_forward_is_rejected_with_a_plain_reason()
    {
        PublishAndDiverge(out GitObjectId theirs);
        RepoContext context = await ops.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(
            () => ops.Sync.PushAsync(context, new SyncPushRequest("origin", "main", false, false, false), null, CancellationToken.None));

        Assert.True(SyncPushRejection.TryParse(error, out SyncPushRejection? rejection));
        Assert.Equal(SyncPushRejectionReason.NonFastForward, rejection.Reason);
        Assert.Contains("commits you do not have", error.Message);
        Assert.Equal(theirs.ToString(), origin.Git("rev-parse", "main"));
    }

    [Fact]
    public async Task Force_with_lease_overwrites_the_remote_when_nobody_else_pushed()
    {
        repo.Git("push", "-u", "origin", "main");
        repo.Git("commit", "--amend", "-m", "first, reworded");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Sync.PushAsync(context, new SyncPushRequest("origin", "main", false, true, false), null, CancellationToken.None);

        Assert.Equal(repo.Head.ToString(), origin.Git("rev-parse", "main"));
    }

    [Fact]
    public async Task Force_with_lease_refuses_when_the_remote_moved_since_the_last_fetch()
    {
        PublishAndDiverge(out GitObjectId theirs);
        repo.Git("commit", "--amend", "-m", "mine, reworded");
        RepoContext context = await ops.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(
            () => ops.Sync.PushAsync(context, new SyncPushRequest("origin", "main", false, true, false), null, CancellationToken.None));

        Assert.True(SyncPushRejection.TryParse(error, out SyncPushRejection? rejection));
        Assert.Equal(SyncPushRejectionReason.StaleLease, rejection.Reason);
        Assert.Equal(theirs.ToString(), origin.Git("rev-parse", "main"));
    }

    [Fact]
    public async Task Push_never_uses_a_bare_force()
    {
        PublishAndDiverge(out GitObjectId theirs);
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(
            () => ops.Sync.PushAsync(context, new SyncPushRequest("origin", "main", false, true, false), null, CancellationToken.None));

        IEnumerable<string[]> pushes = ops.Context.Log.Entries
            .Where(e => e.WorkingDirectory == context.WorktreeRoot && e.Args.Contains("push"))
            .Select(e => e.Args.ToArray())
            .ToArray();
        Assert.All(pushes, args => Assert.DoesNotContain(args, arg => arg is "--force" or "-f"));
        Assert.Contains(pushes, args => args.Contains("--force-with-lease=refs/heads/main") && args.Contains("--force-if-includes"));
        Assert.Equal(theirs.ToString(), origin.Git("rev-parse", "main"));
    }

    [Fact]
    public async Task Push_with_tags_sends_local_tags_too()
    {
        repo.Git("push", "-u", "origin", "main");
        repo.Tag("v1");
        RepoContext context = await ops.OpenAsync(repo);

        await ops.Sync.PushAsync(context, new SyncPushRequest("origin", "main", false, false, true), null, CancellationToken.None);

        Assert.Equal("v1", origin.Git("tag", "--list"));
    }

    [Fact]
    public async Task Push_reports_progress_while_sending_objects()
    {
        RepoContext context = await ops.OpenAsync(repo);
        var progress = new OpsRecordingProgress();

        await ops.Sync.PushAsync(context, new SyncPushRequest("origin", "main", true, false, false), progress, CancellationToken.None);

        Assert.NotEmpty(progress.Reports);
    }

    [Fact]
    public async Task Push_declined_by_a_server_hook_carries_the_servers_words()
    {
        WriteHook(origin, "pre-receive", "echo 'only release managers may push' >&2\nexit 1\n");
        RepoContext context = await ops.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(
            () => ops.Sync.PushAsync(context, new SyncPushRequest("origin", "main", false, false, false), null, CancellationToken.None));

        Assert.True(SyncPushRejection.TryParse(error, out SyncPushRejection? rejection));
        Assert.Equal(SyncPushRejectionReason.HookDeclined, rejection.Reason);
        Assert.Contains("only release managers may push", error.Message);
    }

    [Fact]
    public async Task Push_stopped_by_a_lfs_lock_check_names_the_lock_owner()
    {
        string hook = "echo 'Unable to push 1 locked file(s):' >&2\necho '* assets/hero.psd - Alice' >&2\nexit 1\n";
        WriteHook(repo, "pre-push", hook);
        RepoContext context = await ops.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(
            () => ops.Sync.PushAsync(context, new SyncPushRequest("origin", "main", false, false, false), null, CancellationToken.None));

        Assert.True(SyncPushRejection.TryParse(error, out SyncPushRejection? rejection));
        Assert.Equal(SyncPushRejectionReason.LfsLocked, rejection.Reason);
        Assert.Equal(["assets/hero.psd - Alice"], rejection.Details);
        Assert.Contains("Alice", error.Message);
    }

    [Fact]
    public async Task Push_to_a_remote_that_does_not_exist_keeps_git_own_error()
    {
        RepoContext context = await ops.OpenAsync(repo);

        GitError error = await Assert.ThrowsAsync<GitError>(
            () => ops.Sync.PushAsync(context, new SyncPushRequest("nowhere", "main", false, false, false), null, CancellationToken.None));

        Assert.False(SyncPushRejection.TryParse(error, out _));
    }

    [Fact]
    public async Task Push_refuses_a_remote_name_that_looks_like_an_option()
    {
        RepoContext context = await ops.OpenAsync(repo);

        await Assert.ThrowsAsync<GitError>(
            () => ops.Sync.PushAsync(context, new SyncPushRequest("--mirror", "main", false, false, false), null, CancellationToken.None));
    }

    private void PublishAndDiverge(out GitObjectId theirs)
    {
        repo.Git("push", "-u", "origin", "main");
        using TempRepo other = TempRepo.CloneOf(origin);
        theirs = other.CommitFile("b.txt", "b\n", "theirs");
        other.Git("push", "origin", "main");
        repo.CommitFile("c.txt", "c\n", "mine");
    }

    private static void WriteHook(TempRepo target, string name, string body)
    {
        string hooks = target.Git("rev-parse", "--git-path", "hooks");
        string folder = Path.IsPathRooted(hooks) ? hooks : Path.Combine(target.Path, hooks);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name), HookShebang + body);
    }
}
