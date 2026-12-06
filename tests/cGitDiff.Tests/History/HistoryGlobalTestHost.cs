using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.History;
using cGitDiff.Picker;
using cGitDiff.Platform;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Pickers;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.History;

/// <summary>A History page host that records what the Global map asks of it.</summary>
public sealed class HistoryGlobalFakeHost : IHistoryGlobalHost
{
    public HistoryGlobalFakeHost(HistoryDetailsViewModel details)
    {
        Details = details;
    }

    public HistoryDetailsViewModel Details { get; }

    public bool IsDetailsOpen { get; set; }

    public HistoryViewKind ViewKind { get; set; } = HistoryViewKind.Global;

    public HistoryScopeKind Scope { get; set; } = HistoryScopeKind.CurrentBranch;

    public GitObjectId Selected { get; set; }

    public List<GitObjectId> GoneTo { get; } = [];

    /// <summary>What the map asked of the page, in order: "reload", "goto" and "unreachable".</summary>
    public List<string> Calls { get; } = [];

    public HistoryScopeKind ScopeWhenGoingTo { get; private set; }

    public Task ReloadAsync()
    {
        Calls.Add("reload");
        return Task.CompletedTask;
    }

    public GitObjectId SelectedCommitId()
    {
        return Selected;
    }

    public Task<bool> GoToCommitAsync(GitObjectId id)
    {
        GoneTo.Add(id);
        Calls.Add("goto");
        ScopeWhenGoingTo = Scope;
        return Task.FromResult(true);
    }

    public Task<bool> GoToUnreachableCommitAsync(GitObjectId id)
    {
        GoneTo.Add(id);
        Calls.Add("unreachable");
        return Task.FromResult(true);
    }
}

/// <summary>A Global view model over a real temp repository, with the History page fakes around it; build it on the WPF thread.</summary>
public sealed class HistoryGlobalTestHost : IDisposable
{
    private static readonly TimeSpan ConditionLimit = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan RecheckInterval = TimeSpan.FromMilliseconds(250);
    private const double WindowWidth = 1200;
    private const double WindowHeight = 800;

    public HistoryGlobalTestHost(TempRepo repo)
        : this(repo.Context, TestAsync.Run(repo.Context.OpenAsync(repo.Path)), new PlatformUiDispatcher())
    {
        Repo = repo;
    }

    public HistoryGlobalTestHost(GitTestContext git, RepoContext context, IPlatformUiDispatcher dispatcher)
        : this(git, context, dispatcher, new RepoRefService(git.Clients))
    {
    }

    public HistoryGlobalTestHost(GitTestContext git, RepoContext context, IPlatformUiDispatcher dispatcher, IRepoRefService refService)
    {
        Inner = new HistoryTestHost([]);
        Inner.Workspace.Focus(context);
        Host = new HistoryGlobalFakeHost(Inner.Details);
        var infoLoader = new HistoryRepoInfoLoader(refService, new RepoWorktreeReader(git.Clients), Inner.Remote);
        var refCache = new PickerRefCache(new FakeRefService(), Inner.Workspace);
        var stashActions = new StashActions(Inner.Workspace, new FakeStashService(), Inner.Runner, Inner.Dialogs, Inner.Safety, Inner.Toasts, refCache, new NoServices());

        Model = new HistoryGlobalViewModel(
            Host,
            Inner.Workspace,
            new HistoryGlobalLoader(git.Clients),
            infoLoader,
            Inner.Status,
            Inner.Bisect,
            Inner.Gate,
            dispatcher,
            TimeProvider.System,
            Inner.Menu,
            [Inner.RefContributor],
            stashActions,
            Inner.Navigator,
            Inner.Toasts,
            new HistoryGlobalGlyphText(11));

        Model.Camera.SetViewport(WindowWidth, WindowHeight);
    }

    public TempRepo? Repo { get; }

    public HistoryTestHost Inner { get; }

    public HistoryGlobalFakeHost Host { get; }

    public HistoryGlobalViewModel Model { get; }

    /// <summary>Waits until the condition holds, waking on every change the view model announces; the limit is generous because a loaded machine can be slow, not wrong.</summary>
    public async Task WaitAsync(Func<bool> condition)
    {
        var signal = new SemaphoreSlim(0);
        void OnChanged(object? sender, EventArgs e) => signal.Release();
        void OnCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => signal.Release();
        void OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => signal.Release();
        Model.LayoutChanged += OnChanged;
        Model.SelectionChanged += OnChanged;
        Model.CameraChanged += OnChanged;
        Model.PropertyChanged += OnPropertyChanged;
        Model.Legend.CollectionChanged += OnCollectionChanged;

        try
        {
            using var limit = new CancellationTokenSource(ConditionLimit);

            while (!condition())
            {
                if (!await signal.WaitAsync(RecheckInterval, limit.Token).ConfigureAwait(true) && limit.IsCancellationRequested)
                {
                    throw new TimeoutException("The condition did not become true in time.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException("The condition did not become true in time.");
        }
        finally
        {
            Model.LayoutChanged -= OnChanged;
            Model.SelectionChanged -= OnChanged;
            Model.CameraChanged -= OnChanged;
            Model.PropertyChanged -= OnPropertyChanged;
            Model.Legend.CollectionChanged -= OnCollectionChanged;
            signal.Dispose();
        }
    }

    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime limit = DateTime.UtcNow + ConditionLimit;

        while (!condition())
        {
            if (DateTime.UtcNow > limit)
            {
                throw new TimeoutException("The condition did not become true in time.");
            }

            await Task.Delay(10);
        }
    }

    /// <summary>Starts the map and waits until the load has finished.</summary>
    public async Task LoadAsync()
    {
        Model.Activate();
        await Model.LoadTask;
        await WaitAsync(() => Model.Layout is { IsComplete: true });
    }

    public (double X, double Y) PositionOf(GitObjectId id)
    {
        Assert.True(Model.Layout!.TryGetRow(id, out int row));
        Assert.True(Model.Layout.TryGetPosition(row, out double x, out double y));
        return (Model.Camera.ScreenX(x), Model.Camera.ScreenY(y));
    }

    public void Dispose()
    {
        Model.Dispose();
        Inner.Dispose();
    }

    private sealed class NoServices : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}
