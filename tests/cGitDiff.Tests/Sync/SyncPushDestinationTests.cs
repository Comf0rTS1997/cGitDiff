using cGitDiff.Core.Sync;

namespace cGitDiff.Tests.Sync;

public sealed class SyncPushDestinationTests
{
    [Fact]
    public void An_upstream_with_another_branch_name_is_the_destination()
    {
        Assert.Equal("main", SyncPushDestination.For("fix", "origin/main", "origin"));
    }

    [Fact]
    public void A_slash_in_the_upstream_branch_name_is_kept()
    {
        Assert.Equal("release/1.0", SyncPushDestination.For("hotfix", "origin/release/1.0", "origin"));
    }

    [Theory]
    [InlineData("main", "origin/main")]
    [InlineData("main", null)]
    [InlineData("main", "upstream/other")]
    [InlineData("main", "origin/")]
    public void The_same_name_no_upstream_or_another_remote_means_push_to_the_same_name(string branch, string? upstream)
    {
        Assert.Null(SyncPushDestination.For(branch, upstream, "origin"));
    }
}
