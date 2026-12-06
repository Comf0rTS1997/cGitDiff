using cGitDiff.AppModes;
using cGitDiff.Blame;
using cGitDiff.Compare;
using cGitDiff.Core.Blame;
using cGitDiff.Core.Branch;
using cGitDiff.Core.Compare;
using cGitDiff.Core.Diff;
using cGitDiff.Core.History;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Tag;
using cGitDiff.Diff;
using cGitDiff.History;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Reflog;
using cGitDiff.Safety;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Changes;
using cGitDiff.Tests.History;
using cGitDiff.Windowing;

namespace cGitDiff.Tests.Blame;

/// <summary>The page and window view models of this feature over real Core services and a temp repository, with fakes for the window around them.</summary>
internal sealed class BlameAppHost : IDisposable
{
    private readonly string folder = TempDirectory.Create("blame-app");
    private readonly SettingsHolder settings;
    private readonly List<DiffViewModel> createdDiffs = [];

    public BlameAppHost(TempRepo repo)
    {
        Repo = repo;
        Kit = BlameTestKit.Create();
        settings = new SettingsHolder(folder);
        Launcher = new BlameLauncher(Navigator);
    }

    public TempRepo Repo { get; }

    public BlameTestKit Kit { get; }

    public FakeWorkspace Workspace { get; } = new();

    public FakeShellNavigator Navigator { get; } = new();

    public FakeToastService Toasts { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public FakeDialogService Dialogs { get; } = new();

    public BlameLauncher Launcher { get; }

    public SettingsHolder Settings => settings;

    public cGitDiff.Tests.Changes.FakeFileMenuContributor FileContributor { get; } = new();

    public RepoContext Context { get; private set; } = null!;

    /// <summary>Focuses the workspace on the repository, as opening it in a window does.</summary>
    public async Task FocusAsync()
    {
        Context = await Kit.OpenAsync(Repo);
        Workspace.Focus(Context);
    }

    public BlamePageViewModel CreateBlamePage()
    {
        return CreateBlamePage(Kit.Blame, Kit.Logs);
    }

    public BlamePageViewModel CreateBlamePage(IBlameService blame, IHistoryLogService logs)
    {
        return new BlamePageViewModel(Workspace, Navigator, Launcher, blame, logs, Kit.FileHistory, new RepoRefService(Kit.Context.Clients), settings.Store, Toasts, Clipboard, TimeProvider.System);
    }

    public HistoryFilePageViewModel CreateFileHistoryPage()
    {
        return CreateFileHistoryPage(CreateDiff());
    }

    public HistoryFilePageViewModel CreateFileHistoryPage(DiffViewModel diff)
    {
        return new HistoryFilePageViewModel(Workspace, Navigator, Kit.FileHistory, Launcher, Clipboard, Toasts, diff, TimeProvider.System);
    }

    public CompareViewModel CreateCompare()
    {
        return CreateCompare(Kit.Compare, CreateDiff());
    }

    public CompareViewModel CreateCompare(ICompareService compare, DiffViewModel diff)
    {
        return new CompareViewModel(compare, new RepoRefService(Kit.Context.Clients), diff, CreateCommitDetails(), TimeProvider.System, new MenuFileAggregator([FileContributor]));
    }

    /// <summary>The details pane a Compare window shows for a picked commit, over the real services of the host.</summary>
    public HistoryDetailsViewModel CreateCommitDetails()
    {
        var clients = Kit.Context.Clients;
        var refs = new RepoRefService(clients);
        var runner = new OperationRunner(Workspace, Dialogs, Toasts, new FakeAutostash(), new FakeUiDispatcher());
        var safety = new SafetyGuard(settings.Store, Dialogs);
        var gate = new AppModeGate();
        var actions = new HistoryCommitActions(
            RecordingProxy.Create<IBranchService>(out _),
            RecordingProxy.Create<ITagService>(out _),
            RecordingProxy.Create<IMergeService>(out _),
            refs,
            runner,
            safety,
            Dialogs,
            Toasts,
            Clipboard,
            new HistoryFakeLauncher(),
            new ReflogUndoActions(Workspace, new HistoryFakeUndoService(), Dialogs, safety, runner, Toasts));
        var menu = new HistoryCommitMenu(actions, gate, []);
        var loader = new HistoryRepoInfoLoader(refs, new RepoWorktreeReader(clients), new HistoryRemoteLinkService(clients));
        var compare = new CompareLauncher(RecordingProxy.Create<IWindowingService>(out _), Workspace, Kit.Logs, new CompareWindowRegistry());
        return new HistoryDetailsViewModel(Kit.Logs, Kit.Diffs, CreateDiff(), gate, loader, actions, menu, new MenuFileAggregator([FileContributor]), compare);
    }

    public DiffViewModel CreateDiff()
    {
        return CreateDiff(Kit.Diffs);
    }

    public DiffViewModel CreateDiff(IDiffService diffs)
    {
        var runner = new OperationRunner(Workspace, Dialogs, Toasts, new FakeAutostash(), new FakeUiDispatcher());
        var safety = new SafetyGuard(settings.Store, Dialogs);
        DiffViewModel created = HistoryDiffFactory.Create(diffs, settings.Store, safety, runner, Clipboard, new FakeExternalLauncher());
        createdDiffs.Add(created);
        return created;
    }

    /// <summary>Waits until the diff load a page or window starts by itself has finished, so the repository can be removed afterwards.</summary>
    public static Task SettleAsync(DiffViewModel diff)
    {
        return BlameWait.UntilAsync(() => !diff.IsLoading);
    }

    public void Dispose()
    {
        WaitForDiffLoads();
        settings.Dispose();
        TempDirectory.Delete(folder);
    }

    // A diff a page or window loads by itself may still run git inside the repository when the test ends, and the folder cannot go while it does.
    private void WaitForDiffLoads()
    {
        TestAsync.Run(BlameWait.UntilAsync(() => createdDiffs.All(diff => !diff.IsLoading)));
    }
}
