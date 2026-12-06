using cGitDiff.AppModes;
using cGitDiff.Branch;
using cGitDiff.Core.Diff;
using cGitDiff.Core.History;
using cGitDiff.Core.Repo;
using cGitDiff.Diff;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Safety;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Worktree;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Pickers;

/// <summary>The three pickers of one window over fakes of every service they call, built the way the container builds them.</summary>
public sealed class PickerTestKit : IDisposable
{
    private readonly string folder = TempDirectory.Create("pickers");
    private readonly SettingsHolder settings;
    private readonly ServiceProvider services;

    public PickerTestKit()
        : this(new WorktreeFocusBroker())
    {
    }

    /// <summary>A second window of the same process: it shares the broker, so worktree removals reach both.</summary>
    public PickerTestKit(WorktreeFocusBroker focusBroker)
    {
        FocusBroker = focusBroker;
        settings = new SettingsHolder(folder);
        Gate = new AppModeGate();
        var dispatcher = new FakeUiDispatcher();
        Runner = new OperationRunner(Workspace, Dialogs, Toasts, new FakeAutostash(), dispatcher);
        Safety = new SafetyGuard(settings.Store, Dialogs);
        Coordinator = new PickerCoordinator();
        RefCache = new PickerRefCache(Refs, Workspace);
        Monitor = new WorktreeActivityMonitor(Workspace, WorktreeList, Status, GitTestContext.Shared.Locator, new RepoStateReader(), Toasts, TimeProvider.System);
        services = new ServiceCollection().AddSingleton(_ => CreateDiffViewModel()).AddSingleton<IHistoryLogService>(HistoryLog).BuildServiceProvider();
        BranchActions = new BranchActions(Workspace, Branches, Merges, Sync, Runner, Dialogs, Safety, Toasts, Navigator, Windows, RefCache, HistoryLog, Undo);
        WorktreeActions = new WorktreeActions(Workspace, Worktrees, Status, GitTestContext.Shared.Locator, Monitor, Runner, Dialogs, Toasts, Windows, Launcher, RefCache, HistoryLog, focusBroker);
        StashActions = new StashActions(Workspace, Stashes, Runner, Dialogs, Safety, Toasts, RefCache, services);
    }

    public FakeWorkspace Workspace { get; } = new();

    public FakeToastService Toasts { get; } = new();

    public PickerDialogs Dialogs { get; } = new();

    public AppModeGate Gate { get; }

    public OperationRunner Runner { get; }

    public SafetyGuard Safety { get; }

    public PickerCoordinator Coordinator { get; }

    public PickerRefCache RefCache { get; }

    public WorktreeActivityMonitor Monitor { get; }

    public WorktreeFocusBroker FocusBroker { get; }

    public FakeRefService Refs { get; } = new();

    public FakeBranchService Branches { get; } = new();

    public FakeMergeService Merges { get; } = new();

    public FakeSyncService Sync { get; } = new();

    public FakeStashService Stashes { get; } = new();

    public FakeWorktreeService Worktrees { get; } = new();

    public FakeWorktreeReader WorktreeList { get; } = new();

    public FakeStatusService Status { get; } = new();

    public FakeDiffService Diffs { get; } = new();

    public FakeLauncher Launcher { get; } = new();

    public FakePickerHistoryLog HistoryLog { get; } = new();

    public cGitDiff.Tests.Shell.FakeOperationUndo Undo { get; } = new();

    public FakePickerWindows Windows { get; } = new();

    public FakeNavigator Navigator { get; } = new();

    public BranchActions BranchActions { get; }

    public WorktreeActions WorktreeActions { get; }

    public StashActions StashActions { get; }

    public SettingsHolder Settings => settings;

    public BranchPickerViewModel CreateBranchPicker(params IMenuRefContributor[] contributors)
    {
        return new BranchPickerViewModel(Coordinator, Workspace, Gate, Toasts, RefCache, BranchActions, Safety, contributors);
    }

    public WorktreePickerViewModel CreateWorktreePicker()
    {
        return new WorktreePickerViewModel(Coordinator, Workspace, Gate, Toasts, Monitor, WorktreeActions);
    }

    public StashPickerViewModel CreateStashPicker()
    {
        return new StashPickerViewModel(Coordinator, Workspace, Gate, Toasts, Stashes, StashActions, TimeProvider.System);
    }

    private DiffViewModel CreateDiffViewModel()
    {
        var actions = new DiffFileActions(new FakeClipboard(), new FakeFileDialogs(), Launcher, Runner, new DiffExternalTool(GitTestContext.Shared.Clients), settings.Store);
        return new DiffViewModel(Diffs, new cGitDiff.Tests.Diff.FakeContentReader(), new cGitDiff.Tests.Changes.FakeLfsMarkProvider(), settings.Store, Safety, actions, new DiffActiveView(), []);
    }

    public RepoContext Focus(string name)
    {
        var repo = FakeWorkspace.MakeRepo(name);
        Workspace.Focus(repo);
        return repo;
    }

    public void Dispose()
    {
        WorktreeActions.Dispose();
        Monitor.Dispose();
        RefCache.Dispose();
        services.Dispose();
        settings.Dispose();
        TempDirectory.Delete(folder);
    }
}
