using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.App;

public sealed class ShellNavigatorTests : IDisposable
{
    private static readonly WorkspacePageKey Alpha = new("Alpha", WorkspaceSection.Changes);
    private static readonly WorkspacePageKey Beta = new("Beta", WorkspaceSection.History);
    private static readonly WorkspacePageKey Home = WorkspacePageKeys.Welcome;

    private readonly string folder = TempDirectory.Create("navigator");
    private readonly PageLog log = new();
    private readonly FakeWorkspace workspace = new();
    private readonly FakeToastService toasts = new();
    private readonly SettingsHolder settings;
    private readonly WorkspaceNavigator navigator;

    public ShellNavigatorTests()
    {
        settings = new SettingsHolder(folder);
        var services = new ServiceCollection().AddSingleton(log).BuildServiceProvider();
        WorkspacePageRegistration[] pages =
        [
            new(Alpha, typeof(FakePage)),
            new(Beta, typeof(FakePage)),
            new(Home, typeof(FakePage)),
            new(WorkspacePageKeys.Changes, typeof(FakePage)),
        ];
        navigator = new WorkspaceNavigator(services, pages, workspace, new WorkspaceViewState(settings.Store), toasts);
    }

    public void Dispose()
    {
        navigator.Dispose();
        settings.Dispose();
        TempDirectory.Delete(folder);
    }

    [Fact]
    public async Task Navigate_ShowsAFreshPageAndPassesTheParameter()
    {
        await navigator.NavigateAsync(Alpha, "p1");

        Assert.Equal(Alpha, navigator.CurrentKey);
        var page = Assert.Single(log.Created);
        Assert.Same(page, navigator.CurrentPage);
        Assert.Equal("p1", page.Parameter);
    }

    [Fact]
    public async Task Navigate_ToAnotherPage_LeavesTheOldOneDeactivatedAndDisposed()
    {
        await navigator.NavigateAsync(Alpha, null);
        await navigator.NavigateAsync(Beta, null);

        Assert.True(log.Created[0].Deactivated);
        Assert.True(log.Created[0].Disposed);
        Assert.False(log.Created[1].Deactivated);
    }

    [Fact]
    public async Task Navigate_ToTheSamePageAndParameter_DoesNothing()
    {
        await navigator.NavigateAsync(Alpha, "p1");
        await navigator.NavigateAsync(Alpha, "p1");

        Assert.Single(log.Created);
        Assert.False(navigator.CanGoBack);
    }

    [Fact]
    public async Task BackAndForward_WalkTheHistory_AndANewNavigationClearsForward()
    {
        await navigator.NavigateAsync(Alpha, null);
        await navigator.NavigateAsync(Beta, null);

        await navigator.GoBackAsync();
        Assert.Equal(Alpha, navigator.CurrentKey);
        Assert.True(navigator.CanGoForward);
        Assert.False(navigator.CanGoBack);

        await navigator.GoForwardAsync();
        Assert.Equal(Beta, navigator.CurrentKey);

        await navigator.GoBackAsync();
        await navigator.NavigateAsync(Home, null);
        Assert.False(navigator.CanGoForward);
        Assert.True(navigator.CanGoBack);
    }

    [Fact]
    public async Task AnUnregisteredPage_RaisesAnErrorToast_AndKeepsTheCurrentPage()
    {
        await navigator.NavigateAsync(Alpha, null);

        await navigator.NavigateAsync(new WorkspacePageKey("Nowhere", WorkspaceSection.None), null);

        Assert.Equal(Alpha, navigator.CurrentKey);
        var toast = Assert.Single(toasts.Toasts);
        Assert.Equal(cGitDiff.Toasts.ToastKind.Error, toast.Kind);
        Assert.Contains("Nowhere", toast.Text);
        Assert.False(navigator.CanGoBack);
    }

    [Fact]
    public async Task APageThatFailsToLoad_ShowsAnErrorToast_InsteadOfThrowing()
    {
        log.ThrowOnActivate = new InvalidOperationException("boom");

        await navigator.NavigateAsync(Alpha, null);

        Assert.Equal(Alpha, navigator.CurrentKey);
        Assert.Contains("boom", Assert.Single(toasts.Toasts).Text);
    }

    [Fact]
    public async Task Restore_WithoutARepository_ShowsWelcome()
    {
        await navigator.RestoreAsync();

        Assert.Equal(WorkspacePageKeys.Welcome, navigator.CurrentKey);
    }

    [Fact]
    public async Task EachWorktree_RemembersItsPageAndItsBackStack()
    {
        var first = FakeWorkspace.MakeRepo("wt-one");
        var second = FakeWorkspace.MakeRepo("wt-two");
        workspace.Focus(first);
        await navigator.RestoreAsync();
        await navigator.NavigateAsync(Alpha, "kept");
        await navigator.NavigateAsync(Beta, null);

        workspace.Focus(second);
        await navigator.RestoreAsync();
        Assert.Equal(WorkspacePageKeys.Changes, navigator.CurrentKey);
        Assert.False(navigator.CanGoBack);

        workspace.Focus(first);
        await navigator.RestoreAsync();
        Assert.Equal(Beta, navigator.CurrentKey);
        Assert.True(navigator.CanGoBack);
        await navigator.GoBackAsync();
        Assert.Equal(Alpha, navigator.CurrentKey);
        Assert.Equal("kept", log.Created[^1].Parameter);
    }

    [Fact]
    public async Task ClosingTheRepository_ReturnsToWelcome()
    {
        workspace.Focus(FakeWorkspace.MakeRepo("wt-one"));
        await navigator.RestoreAsync();

        workspace.Close();
        await navigator.RestoreAsync();

        Assert.Equal(WorkspacePageKeys.Welcome, navigator.CurrentKey);
    }

    [Fact]
    public void TwoRegistrationsOfOneKey_AreRefusedAtCreation()
    {
        var services = new ServiceCollection().AddSingleton(log).BuildServiceProvider();
        WorkspacePageRegistration[] pages = [new(Alpha, typeof(FakePage)), new(Alpha, typeof(FakePage))];

        Assert.Throws<InvalidOperationException>(() => new WorkspaceNavigator(services, pages, workspace, new WorkspaceViewState(settings.Store), toasts));
    }
}