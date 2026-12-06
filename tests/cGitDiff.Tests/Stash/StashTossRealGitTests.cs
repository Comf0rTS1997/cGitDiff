using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using cGitDiff.Changes;
using cGitDiff.Dialogs;
using cGitDiff.Core.Repo;
using cGitDiff.Palette;
using cGitDiff.Shell;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Stash;

/// <summary>Every way to stash, driven through the real shell window and the real Changes page over real git: the wait starts at the click, and the list and the stash count follow the stash within a bound.</summary>
[Collection(WpfCollection.Name)]
public sealed class StashTossRealGitTests : IDisposable
{
    private const double WindowWidth = 1280;
    private const double WindowHeight = 800;
    private const double LayoutDeadlineSeconds = 60;
    private const int PassDelayMilliseconds = 20;
    private const int Frames = 120;
    private const double RefreshBoundSeconds = 1.5;
    private const double SlowdownFactor = 4;
    private const double FlightBoundSeconds = 10;
    private const double DebounceSeconds = 30;
    private const int PollMilliseconds = 20;

    private const string StashAllKey = "commit-box-stash-all";
    private const string ThisFileKey = "context-stash-this-file";
    private const string SelectedFilesKey = "context-stash-selected-files";
    private const string UnstagedGroupKey = "group-stash-unstaged";
    private const string StagedGroupKey = "group-stash-staged";
    private const string PaletteKey = "palette-stash-all";
    private const string DialogKey = "dialog-stash-changes";

    private readonly WpfAppFixture wpf;

    public StashTossRealGitTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
    }

    public void Dispose()
    {
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    public static TheoryData<string> EntryPoints => new()
    {
        StashAllKey,
        ThisFileKey,
        SelectedFilesKey,
        UnstagedGroupKey,
        StagedGroupKey,
        PaletteKey,
        DialogKey,
    };

    private static async Task LayOutAsync(FrameworkElement root)
    {
        root.Measure(new Size(WindowWidth, WindowHeight));
        root.Arrange(new Rect(0, 0, WindowWidth, WindowHeight));
        root.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }

    private static async Task UntilLaidOutAsync(FrameworkElement root, Func<bool> done)
    {
        long start = Stopwatch.GetTimestamp();

        while (!done() && Stopwatch.GetElapsedTime(start).TotalSeconds < LayoutDeadlineSeconds)
        {
            await LayOutAsync(root);
            await Task.Delay(PassDelayMilliseconds);
        }

        Assert.True(done(), "The window did not reach the state the test needs.");
    }

    // Returns how long the condition took to become true, or null when it did not within the bound.
    private static Task<double?> WaitAsync(Func<bool> done)
    {
        return WaitAsync(done, RefreshBoundSeconds);
    }

    // A machine that runs git slowly reads the status slowly too, so the bound grows with how long the stash itself took.
    private static double BoundAfter(double stashMilliseconds)
    {
        return RefreshBoundSeconds + (SlowdownFactor * stashMilliseconds / 1000);
    }

    private static async Task<double?> WaitAsync(Func<bool> done, double boundSeconds)
    {
        long start = Stopwatch.GetTimestamp();

        while (Stopwatch.GetElapsedTime(start).TotalSeconds < boundSeconds)
        {
            if (done())
            {
                return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }

            await Task.Delay(PollMilliseconds);
        }

        return done() ? Stopwatch.GetElapsedTime(start).TotalMilliseconds : null;
    }

    private static bool Shows(ChangesViewModel model, string path)
    {
        return model.Items.OfType<ChangesFileItem>().Any(file => file.Path == path);
    }

    private sealed class MenuItemModelFinder
    {
        private readonly IReadOnlyList<cGitDiff.Menus.MenuItemModel> items;

        public MenuItemModelFinder(IReadOnlyList<cGitDiff.Menus.MenuItemModel> items)
        {
            this.items = items;
        }

        public Task Run(string headerStart)
        {
            var item = items.First(entry => entry.Header.StartsWith(headerStart, StringComparison.Ordinal));
            Assert.True(item.IsEnabled, $"{item.Header} is disabled.");
            return ((IAsyncRelayCommand)item.Command!).ExecuteAsync(null);
        }
    }

    private sealed class RealShell : IDisposable
    {
        private readonly TempRepo repo = TempRepo.Init();
        private readonly AppTestComposition app;
        private readonly IServiceScope scope;
        private bool isClosed;

        public RealShell(FakeDialogService dialogs)
            : this(dialogs, _ =>
            {
            })
        {
        }

        public RealShell(FakeDialogService dialogs, Action<IServiceCollection> configure)
        {
            repo.CommitFile("a.txt", "a\n", "first");
            repo.CommitFile("b.txt", "b\n", "second");
            repo.CommitFile("c.txt", "c\n", "third");
            repo.Write("a.txt", "a changed\n");
            repo.Write("b.txt", "b changed\n");
            repo.Write("c.txt", "c changed\n");
            app = new AppTestComposition(services =>
            {
                services.AddScoped<IDialogService>(_ => dialogs);
                configure(services);
            });
            scope = app.Provider.CreateScope();
            Window = scope.ServiceProvider.GetRequiredService<ShellWindow>();
            Window.Closed += (_, _) => isClosed = true;
            Window.ApplyTemplate();
            Root = (FrameworkElement)VisualTreeHelper.GetChild(Window, 0);
            Overlay = (StashTossOverlay)Window.FindName("TossHost");
            Toss = scope.ServiceProvider.GetRequiredService<StashToss>();
            Overlay.Attach(Toss, Frames);
        }

        public TempRepo Repo => repo;

        public ShellWindow Window { get; }

        public FrameworkElement Root { get; }

        public StashTossOverlay Overlay { get; }

        public StashToss Toss { get; }

        public StashTossManualFrames Frames { get; } = new();

        public IServiceProvider Services => scope.ServiceProvider;

        public ChangesViewModel Changes => (ChangesViewModel)Services.GetRequiredService<IWorkspaceNavigator>().CurrentPage!;

        public StashPickerViewModel StashPicker => ((ShellViewModel)Window.DataContext).StatusBar.StashPicker;

        public async Task OpenChangesAsync()
        {
            await Services.GetRequiredService<IWorkspace>().SwitchToAsync(repo.Path, CancellationToken.None);
            await Services.GetRequiredService<IWorkspaceNavigator>().NavigateAsync(WorkspacePageKeys.Changes, null);
            await UntilLaidOutAsync(Root, () => Descendants<ListBoxItem>(Root).Count(item => item.DataContext is ChangesFileItem) >= 3);
            await StashPicker.ReloadAsync();
        }

        public void Dispose()
        {
            if (!isClosed)
            {
                Window.Close();
            }

            scope.Dispose();
            app.Dispose();
            repo.Dispose();
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        if (root is T found)
        {
            yield return found;
        }

        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            foreach (T inner in Descendants<T>(VisualTreeHelper.GetChild(root, index)))
            {
                yield return inner;
            }
        }
    }

    // Starts the stash of one entry point without awaiting it, and says which files it takes and which stay.
    private static (Task Stashing, string[] Taken, string[] Kept) Start(string entry, RealShell shell)
    {
        ChangesViewModel model = shell.Changes;
        ChangesFileItem Unstaged(string path) => model.Items.OfType<ChangesFileItem>().First(file => file.Path == path && file.Group == ChangesGroupKind.Unstaged);

        switch (entry)
        {
            case StashAllKey:
                return (((IAsyncRelayCommand)model.Commit.StashAllCommand).ExecuteAsync(null), ["a.txt", "b.txt", "c.txt"], []);
            case ThisFileKey:
                model.SelectItem(Unstaged("a.txt"), false, false);
                return (new MenuItemModelFinder(model.BuildFileMenu(Unstaged("a.txt"))).Run("Stash this file"), ["a.txt"], ["b.txt", "c.txt"]);
            case SelectedFilesKey:
                model.SelectItem(Unstaged("a.txt"), false, false);
                model.SelectItem(Unstaged("b.txt"), true, false);
                return (new MenuItemModelFinder(model.BuildFileMenu(Unstaged("b.txt"))).Run("Stash 2 selected files"), ["a.txt", "b.txt"], ["c.txt"]);
            case UnstagedGroupKey:
                return (new MenuItemModelFinder(model.BuildGroupMenu(ChangesGroupKind.Unstaged)).Run("Stash unstaged changes"), ["a.txt", "b.txt", "c.txt"], []);
            case StagedGroupKey:
                return (new MenuItemModelFinder(model.BuildGroupMenu(ChangesGroupKind.Staged)).Run("Stash staged changes"), ["c.txt"], ["a.txt", "b.txt"]);
            case PaletteKey:
                return (((IAsyncRelayCommand)shell.Services.GetRequiredService<PaletteCommandRegistry>().Commands.First(command => command.Id == "changes.stash-all").Command).ExecuteAsync(null), ["a.txt", "b.txt", "c.txt"], []);
            default:
                return (((IAsyncRelayCommand)shell.Services.GetRequiredService<PaletteCommandRegistry>().Commands.First(command => command.Id == "stash.push").Command).ExecuteAsync(null), ["a.txt", "b.txt", "c.txt"], []);
        }
    }

    [Theory]
    [MemberData(nameof(EntryPoints))]
    public Task Every_entry_point_starts_its_wait_at_the_click_and_the_list_and_the_count_follow_the_stash(string entry) => wpf.RunAsync(async () =>
    {
        using var shell = new RealShell(new FakeDialogService());
        await shell.OpenChangesAsync();

        if (entry == StagedGroupKey)
        {
            shell.Repo.Git("add", "c.txt");
            shell.Services.GetRequiredService<IWorkspace>().RequestRefresh(cGitDiff.Core.Repo.RepoChangeFlags.All);
            await WaitAsync(() => shell.Changes.Items.OfType<ChangesFileItem>().Any(file => file.Path == "c.txt" && file.Group == ChangesGroupKind.Staged), FlightBoundSeconds);
        }

        long clicked = Stopwatch.GetTimestamp();
        (Task stashing, string[] taken, string[] kept) = Start(entry, shell);

        // Staging the staged group first reads the status, so its wait starts a moment after the click and still before git has run.
        double? waitLag = shell.Overlay.Waits.Count > 0 ? 0 : await WaitAsync(() => shell.Overlay.Waits.Count > 0, FlightBoundSeconds);
        bool gitStillRunning = !stashing.IsCompleted;
        Assert.NotNull(waitLag);
        StashTossWaitView wait = Assert.Single(shell.Overlay.Waits);
        StashTossFlight flight = wait.Flight;
        Assert.Equal(taken.Length, wait.Tiles.Count);

        await stashing;
        double gitTook = Stopwatch.GetElapsedTime(clicked).TotalMilliseconds;
        double? listLag = await WaitAsync(() => taken.All(path => !Shows(shell.Changes, path)), BoundAfter(gitTook));
        double? countLag = await WaitAsync(() => shell.StashPicker.Count == 1, BoundAfter(gitTook));

        Assert.True(gitStillRunning, "The stash call returned before git ran, so the wait cannot have started at the click.");
        Assert.Equal(StashTossOutcome.Succeeded, flight.Outcome);
        Assert.NotNull(listLag);
        Assert.NotNull(countLag);
        Assert.All(kept, path => Assert.True(Shows(shell.Changes, path), $"{path} should stay in the list."));
    });

    [Fact]
    public Task A_second_click_before_the_list_has_caught_up_finds_nothing_and_tosses_nothing_without_an_error() => wpf.RunAsync(async () =>
    {
        var dialogs = new FakeDialogService();
        using var shell = new RealShell(dialogs);
        await shell.OpenChangesAsync();
        var stashAll = (IAsyncRelayCommand)shell.Changes.Commit.StashAllCommand;

        long began = Stopwatch.GetTimestamp();
        await stashAll.ExecuteAsync(null);
        double firstStashMilliseconds = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        bool listStillStale = Shows(shell.Changes, "a.txt");
        Task second = stashAll.ExecuteAsync(null);
        StashTossFlight again = shell.Overlay.Waits.Single(view => view.Flight.Outcome == StashTossOutcome.Pending).Flight;
        await second;

        Assert.True(listStillStale, "Right after the stash the list still shows the stashed files, as it does without the toss.");
        Assert.Equal(StashTossOutcome.Failed, again.Outcome);
        Assert.False(again.IsAirborne);
        Assert.Empty(dialogs.Errors);

        for (int frame = 0; frame < Frames && shell.Overlay.Waits.Any(view => view.Flight == again); frame++)
        {
            shell.Frames.Step(1.0 / 60);
            Assert.DoesNotContain(shell.Overlay.Flights, view => view.Flight == again);
        }

        Assert.NotNull(await WaitAsync(() => shell.StashPicker.Count == 1, BoundAfter(firstStashMilliseconds)));
        await Task.Delay(PollMilliseconds);
        Assert.Equal(1, shell.StashPicker.Count);
        Assert.DoesNotContain(shell.Overlay.Waits, view => view.Flight == again);
        Assert.DoesNotContain(shell.Overlay.Flights, view => view.Flight == again);
    });

    // The watcher here sits on another, quiet repository, so git's own file events never reach it and only the explicit refresh can update the list; that it is raised at once is proven by the watcher and workspace tests.
    [Fact]
    public Task The_list_and_the_count_follow_a_stash_at_once_when_only_the_explicit_refresh_can_reach_them() => wpf.RunAsync(async () =>
    {
        using var quiet = TempRepo.Init();
        quiet.CommitFile("q.txt", "q\n", "first");
        RepoContext quietRepo = await GitTestContext.Shared.OpenAsync(quiet.Path);
        using var shell = new RealShell(new FakeDialogService(), services => services.AddSingleton<IRepoWatcherFactory>(new SlowWatcherFactory(quietRepo)));
        await shell.OpenChangesAsync();
        int events = 0;
        shell.Services.GetRequiredService<IWorkspace>().RepositoryChanged += (_, _) => events++;

        long began = Stopwatch.GetTimestamp();
        await ((IAsyncRelayCommand)shell.Changes.Commit.StashAllCommand).ExecuteAsync(null);
        double stashMilliseconds = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        double? listLag = await WaitAsync(() => !Shows(shell.Changes, "a.txt") && !Shows(shell.Changes, "b.txt") && !Shows(shell.Changes, "c.txt"), BoundAfter(stashMilliseconds));
        double? countLag = await WaitAsync(() => shell.StashPicker.Count == 1, BoundAfter(stashMilliseconds));

        Assert.NotNull(listLag);
        Assert.NotNull(countLag);
        Assert.True(events >= 1, "The list followed the stash without a refresh event.");
    });

    [Fact]
    public Task A_fault_of_the_flight_starter_still_stashes_refreshes_the_list_and_the_count_and_is_reported() => wpf.RunAsync(async () =>
    {
        var faults = new StashTossFaultRecorder();
        using var shell = new RealShell(new FakeDialogService(), services => services.AddSingleton<IStashTossFaultLog>(faults));
        await shell.OpenChangesAsync();
        shell.Toss.Started += (_, _) => throw new InvalidOperationException("the overlay broke");

        long began = Stopwatch.GetTimestamp();
        await ((IAsyncRelayCommand)shell.Changes.Commit.StashAllCommand).ExecuteAsync(null);
        double stashMilliseconds = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        double? listLag = await WaitAsync(() => !Shows(shell.Changes, "a.txt") && !Shows(shell.Changes, "b.txt") && !Shows(shell.Changes, "c.txt"), BoundAfter(stashMilliseconds));
        double? countLag = await WaitAsync(() => shell.StashPicker.Count == 1, BoundAfter(stashMilliseconds));

        Assert.NotNull(listLag);
        Assert.NotNull(countLag);
        Assert.Contains(faults.Reported, fault => fault.Message == "the overlay broke");
    });

    private sealed class SlowWatcherFactory : IRepoWatcherFactory
    {
        private readonly RepoContext watched;

        public SlowWatcherFactory(RepoContext watched)
        {
            this.watched = watched;
        }

        public RepoWatcher Create(RepoContext repo)
        {
            return new RepoWatcher(watched, TimeSpan.FromSeconds(DebounceSeconds));
        }
    }
}
