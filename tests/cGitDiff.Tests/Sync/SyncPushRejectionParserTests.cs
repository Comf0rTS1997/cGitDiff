using cGitDiff.Core.Sync;

namespace cGitDiff.Tests.Sync;

public sealed class SyncPushRejectionParserTests
{
    private const string NonFastForward = """
        To ../origin.git
         ! [rejected]        main -> main (non-fast-forward)
        error: failed to push some refs to '../origin.git'
        hint: Updates were rejected because the tip of your current branch is behind
        """;

    private const string FetchFirst = """
        To ../origin.git
         ! [rejected]        main -> main (fetch first)
        error: failed to push some refs to '../origin.git'
        """;

    private const string StaleLease = """
        To ../origin.git
         ! [rejected]        main -> main (stale info)
        error: failed to push some refs to '../origin.git'
        """;

    private const string HookDeclined = """
        remote: error: GH006: Protected branch update failed for refs/heads/main.
        remote: error: Changes must be made through a pull request.
        To github.com:acme/app.git
         ! [remote rejected] main -> main (protected branch hook declined)
        error: failed to push some refs to 'github.com:acme/app.git'
        """;

    private const string LfsLocked = """
        Locking support detected on remote "origin".
        Unable to push 2 locked file(s):
        * art/logo.psd - Alice
        * art/banner.psd - Bob
        error: failed to push some refs to 'origin'
        """;

    [Fact]
    public void A_non_fast_forward_rejection_is_recognized()
    {
        SyncPushRejection? rejection = SyncPushRejectionParser.Parse(NonFastForward);

        Assert.Equal(SyncPushRejectionReason.NonFastForward, rejection?.Reason);
    }

    [Fact]
    public void A_fetch_first_rejection_counts_as_non_fast_forward()
    {
        SyncPushRejection? rejection = SyncPushRejectionParser.Parse(FetchFirst);

        Assert.Equal(SyncPushRejectionReason.NonFastForward, rejection?.Reason);
    }

    [Fact]
    public void A_stale_lease_is_told_apart_from_a_plain_rejection()
    {
        SyncPushRejection? rejection = SyncPushRejectionParser.Parse(StaleLease);

        Assert.Equal(SyncPushRejectionReason.StaleLease, rejection?.Reason);
    }

    [Fact]
    public void A_declined_hook_keeps_the_servers_explanation()
    {
        SyncPushRejection? rejection = SyncPushRejectionParser.Parse(HookDeclined);

        Assert.Equal(SyncPushRejectionReason.HookDeclined, rejection?.Reason);
        Assert.Contains("Changes must be made through a pull request.", rejection?.Message);
        Assert.Equal(2, rejection?.Details.Count);
    }

    [Fact]
    public void An_lfs_lock_refusal_lists_every_owner()
    {
        SyncPushRejection? rejection = SyncPushRejectionParser.Parse(LfsLocked);

        Assert.Equal(SyncPushRejectionReason.LfsLocked, rejection?.Reason);
        Assert.Equal(["art/logo.psd - Alice", "art/banner.psd - Bob"], rejection?.Details);
        Assert.Contains("Bob", rejection?.Message);
    }

    [Fact]
    public void An_lfs_lock_refusal_wins_over_the_generic_failure_line()
    {
        SyncPushRejection? rejection = SyncPushRejectionParser.Parse(LfsLocked + "\n ! [rejected] main -> main (non-fast-forward)");

        Assert.Equal(SyncPushRejectionReason.LfsLocked, rejection?.Reason);
    }

    [Theory]
    [InlineData("fatal: Authentication failed for 'https://example.com/x.git'")]
    [InlineData("fatal: unable to access 'https://example.com/x.git': Could not resolve host")]
    [InlineData("")]
    public void Failures_that_are_not_rejections_are_not_classified(string stderr)
    {
        Assert.Null(SyncPushRejectionParser.Parse(stderr));
    }
}
