using cGitDiff.AppModes;
using cGitDiff.History;
using cGitDiff.Tests.App;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Shell;

public sealed class ShellStatusBarTests : IDisposable
{
    private readonly ShellTestHost host = new();

    public void Dispose()
    {
        host.Dispose();
    }

    [Fact]
    public void ABranchWithAnUpstream_ShowsTheRemoteBranch_AndAheadBehind()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 2, 1));

        Assert.True(host.StatusBar.HasUpstream);
        Assert.False(host.StatusBar.ShowNoUpstream);
        Assert.Equal("origin/main", host.StatusBar.UpstreamText);
        Assert.Equal("↑2 ↓1", host.StatusBar.AheadBehindText);
    }

    [Fact]
    public void AnUpstreamThatIsGone_IsSaidSo_AndShowsNoAheadBehind()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("feat", "origin/feat", 0, 0) with { UpstreamGone = true });

        Assert.Equal("origin/feat (gone)", host.StatusBar.UpstreamText);
        Assert.False(host.StatusBar.HasAheadBehind);

        host.Monitor.Set(ShellSnapshots.OnBranch("feat", "origin/feat", 0, 0));

        Assert.Equal("origin/feat", host.StatusBar.UpstreamText);
        Assert.True(host.StatusBar.HasAheadBehind);
    }

    [Fact]
    public void ABranchWithoutAnUpstream_SaysSo()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("feature", null, 0, 0));

        Assert.False(host.StatusBar.HasUpstream);
        Assert.True(host.StatusBar.ShowNoUpstream);
        Assert.Equal("no upstream", host.StatusBar.UpstreamText);
    }

    [Fact]
    public void TheHeadCommit_ShowsShortIdSubjectAuthorAndAge()
    {
        host.Time.Now = DateTimeOffset.FromUnixTimeSeconds(3 * 3600 + 5);
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));

        Assert.True(host.StatusBar.HasHead);
        Assert.Equal("0123456", host.StatusBar.HeadShortId);
        Assert.Equal("first commit", host.StatusBar.HeadSubject);
        Assert.Equal("· Ada · 3 hours ago", host.StatusBar.HeadMeta);
        Assert.Contains("Click to show it in History", host.StatusBar.HeadToolTip);
        Assert.Contains("Ada · 3 hours ago", host.StatusBar.HeadToolTip, StringComparison.Ordinal);
    }

    [Fact]
    public void ARepositoryWithoutCommits_SaysSo()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", null, 0, 0) with { Head = null });

        Assert.False(host.StatusBar.HasHead);
        Assert.True(host.StatusBar.ShowNoCommits);
        Assert.False(host.StatusBar.OpenHeadCommand.CanExecute(null));
    }

    [Fact]
    public async Task ClickingTheHeadCommit_ShowsItInHistory()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));

        await host.StatusBar.OpenHeadCommand.ExecuteAsync(null);

        Assert.Equal(WorkspacePageKeys.History, host.Navigator.CurrentKey);
        var request = Assert.IsType<HistoryPageRequest>(host.Pages.Created[^1].Parameter);
        Assert.Equal(ShellSnapshots.Header("x").Id, request.CommitId);
    }

    [Fact]
    public void WhileBisecting_TheStashPickerIsOffWithTheReason_AndAModeStripReplacesTheLeftSide()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);
        Assert.True(host.StatusBar.StashPicker.IsAvailable);

        host.Gate.SetMode(AppMode.Bisect);
        host.Strip.IsActive = true;

        Assert.False(host.StatusBar.StashPicker.IsAvailable);
        Assert.Equal(AppModeGate.BisectDisabledReason, host.StatusBar.StashPicker.ButtonToolTip);
        Assert.True(host.StatusBar.HasModeStrip);
        Assert.Equal("strip", host.StatusBar.ModeStripContent);
    }

    [Fact]
    public void TheChangesBadge_FollowsTheSnapshot()
    {
        host.Workspace.Focus(ShellSnapshots.Repo);

        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0) with { ChangeCount = 4 });

        Assert.Equal(4, host.CommandBar.ChangesCount);
        Assert.True(host.CommandBar.HasChangesCount);

        host.Monitor.Set(ShellSnapshots.OnBranch("main", "origin/main", 0, 0));

        Assert.False(host.CommandBar.HasChangesCount);
    }
}
