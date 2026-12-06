using cGitDiff.AppModes;
using cGitDiff.Compare;
using cGitDiff.Core.Branch;
using cGitDiff.Core.History;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Tag;
using cGitDiff.History;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Reflog;
using cGitDiff.Safety;
using cGitDiff.Tests.App;
using cGitDiff.Windowing;
using cGitDiff.Workspace;

namespace cGitDiff.Tests.History;

/// <summary>A History page view model with its real helpers over fakes of everything that talks to git or the machine.</summary>
public sealed class HistoryTestHost : IDisposable
{
    private readonly string folder;
    private readonly SettingsHolder settings;
    private readonly bool ownsSettings;
    private readonly TimeProvider time;

    public HistoryTestHost(IReadOnlyList<HistoryCommitHeader> commits)
        : this(commits, TempDirectory.Create("history"), null, TimeProvider.System)
    {
    }

    /// <summary>A host whose page clock is the given one, so a test can hold the search debounce back.</summary>
    public HistoryTestHost(IReadOnlyList<HistoryCommitHeader> commits, TimeProvider time)
        : this(commits, TempDirectory.Create("history"), null, time)
    {
    }

    private HistoryTestHost(IReadOnlyList<HistoryCommitHeader> commits, string folder, SettingsHolder? shared, TimeProvider time)
    {
        this.time = time;
        this.folder = folder;
        ownsSettings = shared is null;
        settings = shared ?? new SettingsHolder(folder);
        Commits = commits;
        Logs = new HistoryFakeLogService(commits);
        Workspace = new FakeWorkspace();
        Workspace.Focus(FakeWorkspace.MakeRepo("history-repo"));
        Gate = new AppModeGate();
        Dialogs = new HistoryFakeDialogs();
        Toasts = new FakeToastService();
        Clipboard = new FakeClipboard();
        Launcher = new HistoryFakeLauncher();
        Navigator = new HistoryFakeNavigator();
        Bisect = new HistoryFakeBisect();
        Status = new HistoryFakeStatusService();
        Refs = new HistoryFakeRefService();
        Worktrees = new HistoryFakeWorktreeReader();
        Remote = new HistoryFakeRemoteLinks();
        Diffs = new FakeHistoryDiffService();
        Branches = RecordingProxy.Create<IBranchService>(out RecordingProxy branchCalls);
        Tags = RecordingProxy.Create<ITagService>(out RecordingProxy tagCalls);
        Merges = RecordingProxy.Create<IMergeService>(out RecordingProxy mergeCalls);
        BranchCalls = branchCalls;
        TagCalls = tagCalls;
        MergeCalls = mergeCalls;
        var dispatcher = new FakeUiDispatcher();
        var guard = new SafetyGuard(settings.Store, Dialogs);
        Safety = guard;
        Runner = new OperationRunner(Workspace, Dialogs, Toasts, new FakeAutostash(), dispatcher);
        UndoActions = new ReflogUndoActions(Workspace, UndoService, Dialogs, guard, Runner, Toasts);
        Actions = new HistoryCommitActions(Branches, Tags, Merges, Refs, Runner, guard, Dialogs, Toasts, Clipboard, Launcher, UndoActions);
        Menu = new HistoryCommitMenu(Actions, Gate, [CommitContributor]);
        var loader = new HistoryRepoInfoLoader(Refs, Worktrees, Remote);
        Windows = RecordingProxy.Create<IWindowingService>(out RecordingProxy windowCalls);
        WindowCalls = windowCalls;
        Details = new HistoryDetailsViewModel(Logs, Diffs, HistoryDiffFactory.Create(Diffs, settings.Store, guard, Runner, Clipboard, Launcher), Gate, loader, Actions, Menu, new MenuFileAggregator([FileContributor]), new CompareLauncher(Windows, Workspace, Logs, new CompareWindowRegistry()));
        Model = new HistoryViewModel(
            Workspace,
            Logs,
            loader,
            Status,
            settings.Store,
            new WorkspaceViewState(settings.Store),
            Navigator,
            Bisect,
            Gate,
            dispatcher,
            time,
            Details,
            Menu,
            Actions,
            [RefContributor],
            Windows,
            Dialogs,
            Toasts,
            null,
            CommitGraph);
    }

    public IReadOnlyList<HistoryCommitHeader> Commits { get; }

    public SettingsHolder Settings => settings;

    public HistoryFakeLogService Logs { get; }

    public FakeWorkspace Workspace { get; }

    public AppModeGate Gate { get; }

    public HistoryFakeDialogs Dialogs { get; }

    public FakeToastService Toasts { get; }

    public FakeClipboard Clipboard { get; }

    public HistoryFakeLauncher Launcher { get; }

    public HistoryFakeNavigator Navigator { get; }

    public HistoryFakeBisect Bisect { get; }

    public HistoryFakeStatusService Status { get; }

    public HistoryFakeRefService Refs { get; }

    public HistoryFakeWorktreeReader Worktrees { get; }

    public HistoryFakeRemoteLinks Remote { get; }

    public FakeHistoryDiffService Diffs { get; }

    public IBranchService Branches { get; }

    public ITagService Tags { get; }

    public IMergeService Merges { get; }

    public IWindowingService Windows { get; }

    public RecordingProxy BranchCalls { get; }

    public RecordingProxy TagCalls { get; }

    public RecordingProxy MergeCalls { get; }

    public RecordingProxy WindowCalls { get; }

    public SafetyGuard Safety { get; }

    public OperationRunner Runner { get; }

    public HistoryCommitActions Actions { get; }

    public HistoryCommitMenu Menu { get; }

    public HistoryDetailsViewModel Details { get; }

    public HistoryViewModel Model { get; }

    public HistoryFakeCommitGraphWriter CommitGraph { get; } = new();

    public HistoryFakeUndoService UndoService { get; } = new();

    public ReflogUndoActions UndoActions { get; }

    public HistoryFakeCommitContributor CommitContributor { get; } = new();

    public cGitDiff.Tests.Changes.FakeFileMenuContributor FileContributor { get; } = new();

    public HistoryFakeRefContributor RefContributor { get; } = new();

    public RepoContext Repo => Workspace.Repo!;

    public static Task WaitUntilAsync(Func<bool> condition)
    {
        return WaitUntilAsync(condition, TimeSpan.FromSeconds(10));
    }

    public static async Task WaitUntilAsync(Func<bool> condition, TimeSpan limit)
    {
        DateTime deadline = DateTime.UtcNow + limit;

        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The condition did not become true in time.");
            }

            await Task.Delay(10);
        }
    }

    /// <summary>A second page view model over the same settings and worktree, as when the user comes back to the page.</summary>
    public HistoryTestHost Revisit()
    {
        return new HistoryTestHost(Commits, folder, settings, time);
    }

    public void Dispose()
    {
        Model.Dispose();

        if (ownsSettings)
        {
            settings.Dispose();
            TempDirectory.Delete(folder);
        }
    }
}
