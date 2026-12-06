using System.Windows;
using System.Windows.Input;
using cGitDiff.Compare;
using cGitDiff.Core.Compare;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Blame;
using cGitDiff.Tests.History;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.Compare;

/// <summary>Asking for a pair finds the window that shows it now, even after the refs of that window were edited; real windows, never shown.</summary>
[Collection(WpfCollection.Name)]
public sealed class CompareWindowRekeyTests : IDisposable
{
    private readonly WpfAppFixture wpf;
    private readonly TempRepo repo = TempRepo.Init();
    private readonly BlameAppHost host;
    private readonly OpeningWindows windows;
    private readonly CompareWindowRegistry registry = new();
    private readonly CompareLauncher launcher;

    public CompareWindowRekeyTests(WpfAppFixture wpf)
    {
        this.wpf = wpf;
        host = new BlameAppHost(repo);
        windows = new OpeningWindows(() => new CompareWindow(host.CreateCompare(), host.Dialogs, host.Toasts, host.Navigator, new WindowingPageAccess()));
        launcher = new CompareLauncher(windows, host.Workspace, host.Kit.Logs, registry);
    }

    public void Dispose()
    {
        host.Dispose();
        repo.Dispose();
        Assert.Empty(wpf.TakeUnhandledExceptions());
    }

    private async Task ArrangeAsync()
    {
        repo.CommitFile("shared.txt", "base", "base");
        repo.Branch("feature");
        repo.Branch("other");
        await host.FocusAsync();
    }

    private static CompareViewModel ModelOf(Window window)
    {
        return (CompareViewModel)window.DataContext;
    }

    private async Task SettleAsync(params Window[] opened)
    {
        foreach (Window window in opened)
        {
            await BlameAppHost.SettleAsync(ModelOf(window).Diff);
        }
    }

    [Fact]
    public Task Editing_the_refs_of_a_window_re_keys_it_so_the_new_pair_focuses_it_and_the_old_pair_opens_another() => wpf.RunAsync(async () =>
    {
        await ArrangeAsync();
        launcher.Open(new CompareSpec("main", "feature", true));
        Window first = windows.Opened.Single();

        ModelOf(first).ToText = "other";
        ModelOf(first).ApplyRefsCommand.Execute(null);
        launcher.Open(new CompareSpec("main", "other", true));

        Assert.Single(windows.Opened);
        Assert.Equal([windows.OpenedKeys[0]], windows.Activated);

        launcher.Open(new CompareSpec("main", "feature", true));

        Assert.Equal(2, windows.Opened.Count);
        Assert.NotEqual(windows.OpenedKeys[0], windows.OpenedKeys[1]);
        await SettleAsync([.. windows.Opened]);
        first.Close();
        windows.Opened[1].Close();
    });

    [Fact]
    public Task Swapping_the_sides_re_keys_the_window() => wpf.RunAsync(async () =>
    {
        await ArrangeAsync();
        launcher.Open(new CompareSpec("main", "feature", true));
        Window window = windows.Opened.Single();
        await BlameWait.UntilAsync(() => !ModelOf(window).IsLoading);

        await ModelOf(window).SwapCommand.ExecuteAsync(null);
        launcher.Open(new CompareSpec("feature", "main", true));

        Assert.Single(windows.Opened);
        Assert.Single(windows.Activated);
        await SettleAsync(window);
        window.Close();
    });

    [Fact]
    public Task Toggling_the_dots_keeps_the_key_and_a_pair_asked_with_the_other_dots_finds_the_window() => wpf.RunAsync(async () =>
    {
        await ArrangeAsync();
        launcher.Open(new CompareSpec("main", "feature", true));
        Window window = windows.Opened.Single();
        await BlameWait.UntilAsync(() => !ModelOf(window).IsLoading);

        await ModelOf(window).SetTwoDotCommand.ExecuteAsync(null);
        launcher.Open(new CompareSpec("main", "feature", false));

        Assert.Single(windows.Opened);
        Assert.Single(windows.Activated);
        await SettleAsync(window);
        window.Close();
    });

    [Fact]
    public Task A_window_opened_with_one_side_is_found_while_it_waits_and_re_keyed_once_the_second_side_is_picked() => wpf.RunAsync(async () =>
    {
        await ArrangeAsync();
        launcher.OpenFrom("feature");
        Window window = windows.Opened.Single();
        await BlameWait.UntilAsync(() => !ModelOf(window).IsLoading);

        launcher.OpenFrom("feature");

        Assert.Single(windows.Opened);
        Assert.Single(windows.Activated);

        ModelOf(window).ToText = "other";
        await ModelOf(window).ApplyRefsCommand.ExecuteAsync(null);
        launcher.Open(new CompareSpec("feature", "other", true));

        Assert.Single(windows.Opened);
        Assert.Equal([windows.OpenedKeys[0], windows.OpenedKeys[0]], windows.Activated);

        launcher.OpenFrom("feature");

        Assert.Equal(2, windows.Opened.Count);
        await BlameWait.UntilAsync(() => !ModelOf(windows.Opened[1]).IsLoading);
        await SettleAsync([.. windows.Opened]);
        window.Close();
        windows.Opened[1].Close();
    });

    [Fact]
    public Task A_window_opened_with_one_side_starts_in_the_box_of_the_second_and_a_pair_does_not() => wpf.RunAsync(async () =>
    {
        await ArrangeAsync();
        launcher.OpenFrom("feature");
        launcher.Open(new CompareSpec("main", "feature", true));
        var waiting = (CompareWindow)windows.Opened[0];
        var pair = (CompareWindow)windows.Opened[1];

        waiting.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        pair.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

        Assert.Same(waiting.ToBox, FocusManager.GetFocusedElement(waiting));
        Assert.Null(FocusManager.GetFocusedElement(pair));
        await BlameWait.UntilAsync(() => !ModelOf(waiting).IsLoading && !ModelOf(pair).IsLoading);
        await SettleAsync(waiting, pair);
        waiting.Close();
        pair.Close();
    });

    [Fact]
    public Task Closing_a_window_makes_the_launcher_forget_it_and_open_a_new_one_next_time() => wpf.RunAsync(async () =>
    {
        await ArrangeAsync();
        launcher.Open(new CompareSpec("main", "feature", true));
        Window first = windows.Opened.Single();
        await BlameAppHost.SettleAsync(ModelOf(first).Diff);

        first.Close();
        launcher.Open(new CompareSpec("main", "feature", true));

        Assert.Equal(2, windows.Opened.Count);
        Assert.NotEqual(windows.OpenedKeys[0], windows.OpenedKeys[1]);
        await SettleAsync(windows.Opened[1]);
        windows.Opened[1].Close();
    });

    [Fact]
    public Task A_stale_entry_whose_window_is_gone_is_replaced_instead_of_activating_nothing() => wpf.RunAsync(async () =>
    {
        await ArrangeAsync();
        string pair = CompareKey.For(host.Context, new CompareSpec("main", "feature", true));
        string ghost = registry.Add(pair);

        launcher.Open(new CompareSpec("main", "feature", true));

        Assert.Single(windows.Opened);
        Assert.True(registry.TryFind(pair, out string current));
        Assert.NotEqual(ghost, current);
        Assert.Equal(windows.OpenedKeys[0], current);
        await SettleAsync([.. windows.Opened]);
        windows.Opened[0].Close();
    });

    [Fact]
    public void The_registry_finds_the_window_by_the_pair_it_shows_now_and_forgets_removed_windows()
    {
        var map = new CompareWindowRegistry();
        string first = map.Add("main...feature@repo");
        string second = map.Add("main...other@repo");

        map.Rekey(first, "main...third@repo");

        Assert.True(map.TryFind("main...third@repo", out string found));
        Assert.Equal(first, found);
        Assert.False(map.TryFind("main...feature@repo", out _));
        Assert.True(map.TryFind("main...other@repo", out string other));
        Assert.Equal(second, other);

        map.Remove(second);
        map.Rekey("unknown", "main...x@repo");

        Assert.False(map.TryFind("main...other@repo", out _));
        Assert.False(map.TryFind("main...x@repo", out _));
        Assert.NotEqual(first, second);
    }

    /// <summary>Opens real windows the way the windowing service does: one per key, brought forward when asked again, forgotten when closed.</summary>
    private sealed class OpeningWindows : IWindowingService
    {
        private readonly Func<Window> create;
        private readonly Dictionary<string, Window> live = [];

        public OpeningWindows(Func<Window> create)
        {
            this.create = create;
        }

        /// <summary>Every window that was ever opened.</summary>
        public List<Window> Opened { get; } = [];

        public List<string> OpenedKeys { get; } = [];

        public List<string> Activated { get; } = [];

        public Task<bool> OpenShellAsync(string path) => Task.FromResult(true);

        public Task<bool> FocusWorktreeAsync(IWorkspace requester, string path) => Task.FromResult(true);

        public void ShowShellOrActivate()
        {
        }

        public void ShowSettings()
        {
        }

        public void ShowAbout()
        {
        }

        public bool TryActivate(string key)
        {
            bool isOpen = live.ContainsKey(key);

            if (isOpen)
            {
                Activated.Add(key);
            }

            return isOpen;
        }

        public TWindow OpenOrActivate<TWindow>(string key)
            where TWindow : Window
        {
            return OpenOrActivate<TWindow>(key, (_, _) =>
            {
            });
        }

        public TWindow OpenOrActivate<TWindow>(string key, Action<TWindow, IServiceProvider> initialize)
            where TWindow : Window
        {
            if (TryActivate(key))
            {
                return (TWindow)live[key];
            }

            var window = (TWindow)create();
            initialize(window, null!);
            live[key] = window;
            Opened.Add(window);
            OpenedKeys.Add(key);
            window.Closed += (_, _) => live.Remove(key);
            return window;
        }
    }
}
