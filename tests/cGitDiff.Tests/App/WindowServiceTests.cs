using System.Windows;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Windowing;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.App;

[Collection(WpfCollection.Name)]
public sealed class WindowServiceTests : IDisposable
{
    private readonly WpfAppFixture wpf;

    public WindowServiceTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task OpenShell_OpensAWindowOnTheWorktree_AndAskingAgainActivatesThatWindow() => Run(async (windows, shown, repo, _) =>
    {
        Assert.True(await windows.OpenShellAsync(repo.Path));
        var window = Assert.IsType<ShellWindow>(Assert.Single(shown));
        Assert.Equal(Path.GetFileName(repo.Path), ((ShellViewModel)window.DataContext).Title.Split(' ')[0]);

        Assert.True(await windows.OpenShellAsync(repo.Path));

        Assert.Single(shown);
        Assert.True(windows.TryActivate(WindowingKeys.Shell(repo.Path)));
    });

    [Fact]
    public Task TwoWorktrees_GetTwoWindows_EachWithItsOwnWorkspace() => Run(async (windows, shown, repo, second) =>
    {
        await windows.OpenShellAsync(repo.Path);
        await windows.OpenShellAsync(second.Path);

        Assert.Equal(2, shown.Count);
        var first = ((ShellViewModel)shown[0].DataContext).Navigator;
        var other = ((ShellViewModel)shown[1].DataContext).Navigator;
        Assert.NotSame(first, other);
    });

    [Fact]
    public Task FocusWorktree_ActivatesTheWindowThatAlreadyHasIt_InsteadOfSwitching() => Run(async (windows, shown, repo, second) =>
    {
        await windows.OpenShellAsync(repo.Path);
        await windows.OpenShellAsync(second.Path);
        var firstScope = ((ShellViewModel)shown[0].DataContext).Navigator;
        var requester = new FakeWorkspace();

        Assert.True(await windows.FocusWorktreeAsync(requester, repo.Path));

        Assert.Null(requester.Repo);
        Assert.Equal(2, shown.Count);
        Assert.NotNull(firstScope);
    });

    [Fact]
    public Task FocusWorktree_SwitchesTheRequestingWindow_WhenNoWindowHasTheWorktree() => Run(async (windows, shown, repo, _) =>
    {
        var requester = new FakeWorkspace();

        Assert.True(await windows.FocusWorktreeAsync(requester, repo.Path));

        Assert.NotNull(requester.Repo);
        Assert.Empty(shown);
    });

    [Fact]
    public Task OpenShell_ReusesAnEmptyWelcomeWindow() => Run(async (windows, shown, repo, _) =>
    {
        windows.ShowShellOrActivate();
        var welcome = Assert.Single(shown);

        await windows.OpenShellAsync(repo.Path);

        Assert.Single(shown);
        Assert.Same(welcome, shown[0]);
        Assert.StartsWith(Path.GetFileName(repo.Path), ((ShellViewModel)welcome.DataContext).Title, StringComparison.Ordinal);
    });

    [Fact]
    public Task ShowShellOrActivate_OpensWelcomeOnce() => Run((windows, shown, _, _) =>
    {
        windows.ShowShellOrActivate();
        windows.ShowShellOrActivate();

        Assert.Single(shown);
        Assert.Equal(AppIdentity.Name, ((ShellViewModel)shown[0].DataContext).Title);
        return Task.CompletedTask;
    });

    [Fact]
    public Task KeyedWindows_OpenOncePerKey_InitializeOnce_AndReopenAfterClosing() => Run((windows, shown, _, _) =>
    {
        var initialized = 0;
        var first = windows.OpenOrActivate<cGitDiff.Reflog.ReflogWindow>("keyed-window", (_, _) => initialized++);
        var again = windows.OpenOrActivate<cGitDiff.Reflog.ReflogWindow>("keyed-window", (_, _) => initialized++);

        Assert.Same(first, again);
        Assert.Equal(1, initialized);
        Assert.Single(shown);

        first.Close();
        var reopened = windows.OpenOrActivate<cGitDiff.Reflog.ReflogWindow>("keyed-window");

        Assert.NotSame(first, reopened);
        Assert.Equal(2, shown.Count);
        Assert.False(windows.TryActivate(WindowingKeys.Compare("a..b")));
        return Task.CompletedTask;
    });

    [Fact]
    public Task SettingsAndAbout_OpenNoWindowOfTheirOwn_SinceTheyAreDialogsOverAShell() => Run((windows, shown, _, _) =>
    {
        windows.ShowSettings();
        windows.ShowAbout();

        Assert.Empty(shown);
        return Task.CompletedTask;
    });

    // A real Show makes the window visible, so the service shows it once; the fake records the same.
    private static void ShowOnce(List<Window> shown, Window window)
    {
        if (!shown.Contains(window))
        {
            shown.Add(window);
        }
    }

    private Task Run(Func<WindowingService, List<Window>, TempRepo, TempRepo, Task> body) => wpf.RunAsync(async () =>
    {
        using var app = new AppTestComposition();
        using var repo = TempRepo.Init();
        repo.CommitFile("a.txt", "one\n", "first");
        using var second = TempRepo.Init();
        second.CommitFile("b.txt", "two\n", "first");
        var shown = new List<Window>();
        var windows = new WindowingService(app.Provider, app.Provider.GetRequiredService<cGitDiff.Core.Repo.RepoLocator>(), app.Provider.GetRequiredService<WindowingPlacementKeeper>(), window => ShowOnce(shown, window));
        try
        {
            await body(windows, shown, repo, second);
        }
        finally
        {
            foreach (var window in shown.ToList())
            {
                window.Close();
            }
        }
    });
}