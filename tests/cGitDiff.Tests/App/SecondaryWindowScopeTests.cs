using System.ComponentModel;
using System.Windows;
using cGitDiff.AppModes;
using cGitDiff.Core.Git;
using cGitDiff.Core.Repo;
using cGitDiff.Dialogs;
using cGitDiff.History;
using cGitDiff.Operations;
using cGitDiff.Settings;
using cGitDiff.Shell;
using cGitDiff.Toasts;
using cGitDiff.Worktree;
using cGitDiff.Windowing;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.App;

/// <summary>A window that is not the shell window of a worktree still works on that worktree: its state, mode and navigation are the worktree's.</summary>
[Collection(WpfCollection.Name)]
public sealed class SecondaryWindowScopeTests : IDisposable
{
    private const string LocalChangesStderr = "error: Your local changes to the following files would be overwritten by checkout:\n\ta.txt\nPlease commit your changes or stash them before you switch branches.\nAborting";

    private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(120);

    private readonly WpfAppFixture wpf;

    public SecondaryWindowScopeTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    [Fact]
    public Task TheScopeOfASecondaryWindow_HasAWorkspaceFocusedOnTheWorktree() => Run(async world =>
    {
        var repo = await world.OpenAsync(world.First);

        var provider = world.OpenSecondary(repo, "second");

        var workspace = provider.GetRequiredService<IWorkspace>();
        Assert.Equal(repo, workspace.Repo);
        Assert.Equal(WorkspaceKeys.ForWorktree(repo.WorktreeRoot), workspace.WorktreeKey);
    });

    [Fact]
    public Task AWindowOpenedWithoutAWorktree_StaysUnlinked() => Run(world =>
    {
        var provider = world.OpenSecondary(null, "settings");

        Assert.Null(provider.GetRequiredService<IWorkspace>().Repo);
        Assert.Equal(AppMode.Normal, provider.GetRequiredService<IAppModeGate>().Mode);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheAutostash_IsOfferedFromTheRunnerOfASecondaryWindow_OnItsWorktree() => Run(async world =>
    {
        var repo = await world.OpenAsync(world.First);
        var provider = world.OpenSecondary(repo, "second");
        var runner = provider.GetRequiredService<IOperationRunner>();
        var attempts = 0;
        var request = new OperationRequest<int>(
            "Checkout",
            (_, _) => attempts++ == 0 ? throw new GitError(["checkout"], 1, LocalChangesStderr) : Task.FromResult(1),
            RepoChangeFlags.All) { OfferAutostash = true };

        var result = await runner.RunAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal([repo], world.Autostash.Repos);
        Assert.Single(world.Dialogs.Confirms);
    });

    [Fact]
    public Task TheModeOfASecondaryWindow_FollowsItsWorktree_WhenTheShellWindowBisects() => Run(async world =>
    {
        var repo = await world.OpenAsync(world.First);
        var shell = await world.OpenShellAsync(world.First);
        var provider = world.OpenSecondary(repo, "second");
        var gate = provider.GetRequiredService<IAppModeGate>();
        Assert.Equal(AppMode.Normal, gate.Mode);

        shell.ViewModel.Gate.SetMode(AppMode.Bisect);

        Assert.Equal(AppMode.Bisect, gate.Mode);
        Assert.False(gate.IsNormal);
        shell.ViewModel.Gate.SetMode(AppMode.Normal);
        Assert.Equal(AppMode.Normal, gate.Mode);
    });

    [Fact]
    public Task AWindowOpenedDuringABisect_StartsInBisectMode() => Run(async world =>
    {
        var repo = await world.OpenAsync(world.First);
        var shell = await world.OpenShellAsync(world.First);
        shell.ViewModel.Gate.SetMode(AppMode.Bisect);

        var provider = world.OpenSecondary(repo, "second");

        Assert.Equal(AppMode.Bisect, provider.GetRequiredService<IAppModeGate>().Mode);
    });

    [Fact]
    public Task TheModeOfAnotherWorktree_DoesNotReachAWindowOfThisOne() => Run(async world =>
    {
        var repo = await world.OpenAsync(world.First);
        var shellOfOther = await world.OpenShellAsync(world.Second);
        var provider = world.OpenSecondary(repo, "second");

        shellOfOther.ViewModel.Gate.SetMode(AppMode.Bisect);

        Assert.Equal(AppMode.Normal, provider.GetRequiredService<IAppModeGate>().Mode);
    });

    [Fact]
    public Task Navigation_FromASecondaryWindow_HappensInTheShellWindowOfItsWorktree() => Run(async world =>
    {
        var repo = await world.OpenAsync(world.First);
        var shell = await world.OpenShellAsync(world.First);
        var provider = world.OpenSecondary(repo, "second");

        await provider.GetRequiredService<IWorkspaceNavigator>().NavigateAsync(WorkspacePageKeys.Changes, null);

        Assert.Equal(WorkspacePageKeys.Changes, shell.ViewModel.Navigator.CurrentKey);
        Assert.Null(provider.GetRequiredService<IWorkspaceNavigator>().CurrentKey);
    });

    [Fact]
    public Task Navigation_WhenTheShellWindowIsGone_SaysSoInsteadOfCrashing() => Run(async world =>
    {
        var repo = await world.OpenAsync(world.First);
        var provider = world.OpenSecondary(repo, "second");

        await provider.GetRequiredService<IWorkspaceNavigator>().NavigateAsync(WorkspacePageKeys.Changes, null);

        Assert.Empty(world.Shown.OfType<ShellWindow>());
    });

    [Fact]
    public Task TheSameKey_OpensOneWindow_AndTheCommitKeyDiffersPerWorktree() => Run(async world =>
    {
        var first = await world.OpenAsync(world.First);
        var second = await world.OpenAsync(world.Second);
        const string Sha = "0123456789abcdef0123456789abcdef01234567";

        var keyA = WindowingKeys.Commit(first, Sha);
        var keyB = WindowingKeys.Commit(second, Sha);
        var opened = world.Windows.OpenSecondary<cGitDiff.Reflog.ReflogWindow>(first, keyA, (_, _) =>
        {
        });
        var again = world.Windows.OpenSecondary<cGitDiff.Reflog.ReflogWindow>(first, keyA, (_, _) =>
        {
        });
        world.Windows.OpenSecondary<cGitDiff.Reflog.ReflogWindow>(second, keyB, (_, _) =>
        {
        });

        Assert.Same(opened, again);

        Assert.NotEqual(keyA, keyB);
        Assert.Equal(2, world.Shown.Count);
    });

    [Fact]
    public Task TwoOpensAtOnce_EachGetTheirOwnWindow_NeitherSwitchesTheOthers() => Run(async world =>
    {
        world.Windows.ShowShellOrActivate();

        var results = await Task.WhenAll(world.Windows.OpenShellAsync(world.First), world.Windows.OpenShellAsync(world.Second));

        Assert.All(results, Assert.True);
        var keys = world.Windows.Shells.Select(entry => entry.Workspace.WorktreeKey).ToList();
        Assert.Equal(2, keys.Count);
        Assert.Equal(2, keys.Distinct().Count());
        Assert.Contains(WorkspaceKeys.ForWorktree(world.First), keys);
        Assert.Contains(WorkspaceKeys.ForWorktree(world.Second), keys);
    });

    [Fact]
    public Task AForwardedPath_SwitchesTheRunningWindow_InsteadOfOpeningANewOne() => Run(async world =>
    {
        var shell = await world.OpenShellAsync(world.First);

        var opened = await world.Windows.OpenInRunningWindowAsync(world.Second);

        Assert.True(opened);
        Assert.Same(shell, Assert.Single(world.Windows.Shells));
        Assert.Equal(WorkspaceKeys.ForWorktree(world.Second), shell.Workspace.WorktreeKey);
    });

    [Fact]
    public Task AForwardedPath_ThatAWindowAlreadyShows_BringsThatWindowForward_WithoutSwitching() => Run(async world =>
    {
        var first = await world.OpenShellAsync(world.First);
        var second = await world.OpenShellAsync(world.Second);

        await world.Windows.OpenInRunningWindowAsync(world.First);

        Assert.Equal(2, world.Windows.Shells.Count);
        Assert.Equal(WorkspaceKeys.ForWorktree(world.First), first.Workspace.WorktreeKey);
        Assert.Equal(WorkspaceKeys.ForWorktree(world.Second), second.Workspace.WorktreeKey);
    });

    [Fact]
    public Task AForwardedPath_SwitchesTheWindowUsedLast_WhenSeveralAreOpen() => Run(async world =>
    {
        var first = await world.OpenShellAsync(world.First);
        var second = await world.OpenShellAsync(world.Second);
        var third = world.NewRepo();

        await world.Windows.OpenInRunningWindowAsync(third);

        Assert.Equal(2, world.Windows.Shells.Count);
        Assert.Equal(WorkspaceKeys.ForWorktree(world.First), first.Workspace.WorktreeKey);
        Assert.Equal(WorkspaceKeys.ForWorktree(third), second.Workspace.WorktreeKey);
    });

    [Fact]
    public Task AForwardedPath_NeverSwitchesAWindowThatIsBisecting_ItOpensANewOne() => Run(async world =>
    {
        var bisecting = await world.OpenShellAsync(world.First);
        ((AppModeGate)bisecting.ViewModel.Gate).SetMode(AppMode.Bisect);

        await world.Windows.OpenInRunningWindowAsync(world.Second);

        Assert.Equal(2, world.Windows.Shells.Count);
        Assert.Equal(WorkspaceKeys.ForWorktree(world.First), bisecting.Workspace.WorktreeKey);
        Assert.Contains(world.Windows.Shells, entry => entry.Workspace.WorktreeKey == WorkspaceKeys.ForWorktree(world.Second));
    });

    [Fact]
    public Task AForwardedPath_ThatABisectingWindowShowsAlready_BringsThatWindowForward() => Run(async world =>
    {
        var bisecting = await world.OpenShellAsync(world.First);
        ((AppModeGate)bisecting.ViewModel.Gate).SetMode(AppMode.Bisect);

        await world.Windows.OpenInRunningWindowAsync(world.First);

        Assert.Same(bisecting, Assert.Single(world.Windows.Shells));
    });

    [Fact]
    public Task AForwardedPath_UsesTheEmptyWelcomeWindow_WithoutOpeningAnother() => Run(async world =>
    {
        world.Windows.ShowShellOrActivate();
        var welcome = Assert.Single(world.Windows.Shells);

        await world.Windows.OpenInRunningWindowAsync(world.First);

        Assert.Same(welcome, Assert.Single(world.Windows.Shells));
        Assert.Equal(WorkspaceKeys.ForWorktree(world.First), welcome.Workspace.WorktreeKey);
    });

    [Fact]
    public Task AForwardedPath_WithNoWindowOpen_OpensOne() => Run(async world =>
    {
        Assert.True(await world.Windows.OpenInRunningWindowAsync(world.First));

        Assert.Equal(WorkspaceKeys.ForWorktree(world.First), Assert.Single(world.Windows.Shells).Workspace.WorktreeKey);
    });

    [Fact]
    public Task APathOpenedForANewWindow_StillOpensANewWindow() => Run(async world =>
    {
        await world.OpenShellAsync(world.First);

        await world.Windows.OpenShellAsync(world.Second);

        Assert.Equal(2, world.Windows.Shells.Count);
    });

    [Fact]
    public Task AWorktreeThatFailsToOpen_IsReported_AndDoesNotBlockTheNextOpen() => Run(async world =>
    {
        world.Windows.ShowShellOrActivate();
        var notARepo = world.NewFolder();

        var failed = await world.Windows.OpenShellAsync(notARepo);
        var opened = await world.Windows.OpenShellAsync(world.First);

        Assert.False(failed);
        Assert.True(opened);
    });

    [Fact]
    public Task ASecondaryWindow_ClosesWhenItsWorkspaceIsRetargetedAway() => Run(async world =>
    {
        var repo = await world.OpenAsync(world.Second);
        IServiceProvider? provider = null;
        var window = world.Windows.OpenSecondary<cGitDiff.Reflog.ReflogWindow>(repo, "of-second", (_, scope) => provider = scope);
        var closed = false;
        window.Closed += (_, _) => closed = true;

        await provider!.GetRequiredService<IWorkspace>().SwitchToAsync(world.First, CancellationToken.None);

        Assert.True(closed);
    });

    [Fact]
    public Task ASecondaryWindow_StaysOpenWhenItsWorkspaceIsFocusedOnTheSameWorktreeAgain() => Run(async world =>
    {
        var repo = await world.OpenAsync(world.Second);
        IServiceProvider? provider = null;
        var window = world.Windows.OpenSecondary<cGitDiff.Reflog.ReflogWindow>(repo, "of-second", (_, scope) => provider = scope);
        var closed = false;
        window.Closed += (_, _) => closed = true;

        await provider!.GetRequiredService<IWorkspace>().SwitchToAsync(world.Second, CancellationToken.None);

        Assert.False(closed);
    });

    [Fact]
    public Task ACommitWindowOfAWorktree_ClosesWhenAnotherWindowRemovesThatWorktree() => Run(async world =>
    {
        var main = await world.OpenAsync(world.First);
        var linkedPath = world.AddLinkedWorktree();
        var linked = await world.OpenAsync(linkedPath);
        using var viewer = world.OpenScope(linked);
        HistoryCommitWindow.OpenCommit(viewer.ServiceProvider.GetRequiredService<IWindowingService>(), linked, world.FirstHead);
        var window = Assert.Single(world.Shown.OfType<HistoryCommitWindow>());
        await LoadedAsync(window);
        var closed = false;
        window.Closed += (_, _) => closed = true;
        using var remover = world.OpenScope(main);
        var info = Assert.Single(await remover.ServiceProvider.GetRequiredService<IRepoWorktreeReader>().ListAsync(main, CancellationToken.None), worktree => !worktree.IsMain);

        await remover.ServiceProvider.GetRequiredService<WorktreeActions>().RemoveAsync(info);

        Assert.False(Directory.Exists(linkedPath));
        Assert.True(closed);
    });

    [Fact]
    public Task AnyWindowOfAWorktree_ClosesWhenAnotherWindowRemovesThatWorktree_WhetherOrNotItBuildsWorktreeActions() => Run(async world =>
    {
        var main = await world.OpenAsync(world.First);
        var linkedPath = world.AddLinkedWorktree();
        var linked = await world.OpenAsync(linkedPath);
        var window = world.Windows.OpenSecondary<cGitDiff.Reflog.ReflogWindow>(linked, "of-linked", (_, _) =>
        {
        });
        var closed = false;
        window.Closed += (_, _) => closed = true;
        using var remover = world.OpenScope(main);
        var info = Assert.Single(await remover.ServiceProvider.GetRequiredService<IRepoWorktreeReader>().ListAsync(main, CancellationToken.None), worktree => !worktree.IsMain);

        await remover.ServiceProvider.GetRequiredService<WorktreeActions>().RemoveAsync(info);

        Assert.False(Directory.Exists(linkedPath));
        Assert.True(closed);
    });

    [Fact]
    public Task ACommitWindowOfAnotherWorktree_StaysOpenWhenAWorktreeIsRemoved() => Run(async world =>
    {
        var main = await world.OpenAsync(world.First);
        var linkedPath = world.AddLinkedWorktree();
        using var viewer = world.OpenScope(main);
        HistoryCommitWindow.OpenCommit(viewer.ServiceProvider.GetRequiredService<IWindowingService>(), main, world.FirstHead);
        var window = Assert.Single(world.Shown.OfType<HistoryCommitWindow>());
        await LoadedAsync(window);
        var closed = false;
        window.Closed += (_, _) => closed = true;
        using var remover = world.OpenScope(main);
        var info = Assert.Single(await remover.ServiceProvider.GetRequiredService<IRepoWorktreeReader>().ListAsync(main, CancellationToken.None), worktree => !worktree.IsMain);

        await remover.ServiceProvider.GetRequiredService<WorktreeActions>().RemoveAsync(info);

        Assert.False(Directory.Exists(linkedPath));
        Assert.False(closed);
    });

    [Fact]
    public Task TheCommitWindowKey_IsTheKeyOfTheWorktreeAndTheCommit() => Run(async world =>
    {
        var main = await world.OpenAsync(world.First);

        using var viewer = world.OpenScope(main);
        var windows = viewer.ServiceProvider.GetRequiredService<IWindowingService>();

        HistoryCommitWindow.OpenCommit(windows, main, world.FirstHead);
        HistoryCommitWindow.OpenCommit(windows, main, world.FirstHead);

        Assert.Single(world.Shown.OfType<HistoryCommitWindow>());
        Assert.True(windows.TryActivate(WindowingKeys.Commit(main, world.FirstHead.ToString())));
    });

    // The window reads its commit in the worktree on its own, and a running git there would keep the folder from being removed.
    private static async Task LoadedAsync(HistoryCommitWindow window)
    {
        var details = (HistoryDetailsViewModel)window.DataContext;
        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!details.IsLoading)
            {
                loaded.TrySetResult();
            }
        }

        details.PropertyChanged += OnChanged;

        try
        {
            OnChanged(details, new PropertyChangedEventArgs(nameof(details.IsLoading)));
            await loaded.Task.WaitAsync(LoadTimeout);
        }
        finally
        {
            details.PropertyChanged -= OnChanged;
        }
    }

    private Task Run(Func<SecondaryWorld, Task> body) => wpf.RunAsync(async () =>
    {
        using var world = new SecondaryWorld();
        await body(world);
    });

    /// <summary>The real container with a fake dialog, autostash and toast, two real repositories and a window service that only records the windows.</summary>
    private sealed class SecondaryWorld : IDisposable
    {
        private readonly AppTestComposition app;
        private readonly TempRepo firstRepo = TempRepo.Init();
        private readonly TempRepo secondRepo = TempRepo.Init();
        private readonly List<string> folders = [];
        private readonly List<TempRepo> extraRepos = [];

        public SecondaryWorld()
        {
            firstRepo.CommitFile("a.txt", "one\n", "first");
            secondRepo.CommitFile("b.txt", "two\n", "first");
            Dialogs = new FakeDialogService();
            Autostash = new FakeAutostash();
            app = new AppTestComposition(services =>
            {
                services.AddScoped<IDialogService>(_ => Dialogs);
                services.AddSingleton<IOperationAutostash>(Autostash);

                // The scoped window service of every scope reaches this one, which records windows and never shows one.
                services.AddSingleton(provider => new WindowingService(provider, provider.GetRequiredService<RepoLocator>(), provider.GetRequiredService<WindowingPlacementKeeper>(), ShowOnce));
            });
            Windows = app.Provider.GetRequiredService<WindowingService>();
        }

        public FakeDialogService Dialogs { get; }

        public FakeAutostash Autostash { get; }

        public WindowingService Windows { get; }

        public List<Window> Shown { get; } = [];

        public string First => firstRepo.Path;

        public GitObjectId FirstHead => firstRepo.Head;

        public string Second => secondRepo.Path;

        public Task<RepoContext> OpenAsync(string path)
        {
            return app.Provider.GetRequiredService<RepoLocator>().OpenAsync(path, CancellationToken.None);
        }

        public string AddLinkedWorktree()
        {
            firstRepo.AddWorktree("linked", "side", true);
            return firstRepo.WorktreePath("linked");
        }

        /// <summary>A window scope of its own on the worktree, the way a shell window has one.</summary>
        public IServiceScope OpenScope(RepoContext repo)
        {
            var scope = app.Provider.CreateScope();
            scope.ServiceProvider.GetRequiredService<WindowingSecondaryLink>().Attach(repo);
            return scope;
        }

        public string NewRepo()
        {
            var repo = TempRepo.Init();
            repo.CommitFile("c.txt", "three\n", "first");
            extraRepos.Add(repo);
            return repo.Path;
        }

        public string NewFolder()
        {
            var folder = TempDirectory.Create("not-a-repo");
            folders.Add(folder);
            return folder;
        }

        public async Task<WindowingShellEntry> OpenShellAsync(string path)
        {
            Assert.True(await Windows.OpenShellAsync(path));
            var key = WorkspaceKeys.ForWorktree(path);
            return Windows.Shells.Single(entry => entry.Workspace.WorktreeKey == key);
        }

        public IServiceProvider OpenSecondary(RepoContext? repo, string key)
        {
            IServiceProvider? captured = null;
            Windows.OpenSecondary<cGitDiff.Reflog.ReflogWindow>(repo, key, (_, provider) => captured = provider);
            return captured ?? throw new InvalidOperationException("The window was already open, so it was not initialized.");
        }

        public void Dispose()
        {
            foreach (var window in Shown.ToList())
            {
                window.Close();
            }

            app.Dispose();
            firstRepo.Dispose();
            secondRepo.Dispose();
            foreach (var extra in extraRepos)
            {
                extra.Dispose();
            }

            foreach (var folder in folders)
            {
                TempDirectory.Delete(folder);
            }
        }

        private void ShowOnce(Window window)
        {
            if (!Shown.Contains(window))
            {
                Shown.Add(window);
            }
        }
    }
}
