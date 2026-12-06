using cGitDiff.Windowing;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.App;

/// <summary>The one rule of a standalone window: it may not open pages in the main window, so contributors offer nothing for them and a navigation that still arrives is declined.</summary>
public sealed class WindowingPageAccessTests : IDisposable
{
    private static readonly WorkspacePageKey Alpha = new("Alpha", WorkspaceSection.History);

    private readonly string folder = TempDirectory.Create("page-access");
    private readonly PageLog log = new();
    private readonly FakeToastService toasts = new();
    private readonly SettingsHolder settings;
    private readonly WorkspaceNavigator navigator;
    private readonly List<(WorkspacePageKey Key, object? Parameter)> routed = [];

    public WindowingPageAccessTests()
    {
        settings = new SettingsHolder(folder);
        var services = new ServiceCollection().AddSingleton(log).BuildServiceProvider();
        WorkspacePageRegistration[] pages = [new(Alpha, typeof(FakePage)), new(WorkspacePageKeys.Welcome, typeof(FakePage))];
        navigator = new WorkspaceNavigator(services, pages, new FakeWorkspace(), new WorkspaceViewState(settings.Store), toasts);
    }

    public void Dispose()
    {
        navigator.Dispose();
        settings.Dispose();
        TempDirectory.Delete(folder);
    }

    [Fact]
    public void A_window_may_open_pages_until_it_is_restricted()
    {
        var access = new WindowingPageAccess();
        Assert.True(access.CanOpenPages);

        access.Restrict(navigator, toasts);

        Assert.False(access.CanOpenPages);
    }

    [Fact]
    public async Task A_restricted_window_declines_a_navigation_that_still_arrives_and_says_so()
    {
        navigator.RouteTo((key, parameter) =>
        {
            routed.Add((key, parameter));
            return Task.CompletedTask;
        });
        new WindowingPageAccess().Restrict(navigator, toasts);

        await navigator.NavigateAsync(Alpha, "p1");

        Assert.Empty(routed);
        Assert.Empty(log.Created);
        Assert.Contains(toasts.Toasts, toast => toast.Kind == cGitDiff.Toasts.ToastKind.Info);
    }
}
