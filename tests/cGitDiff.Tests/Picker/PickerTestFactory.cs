using cGitDiff.AppModes;
using cGitDiff.Branch;
using cGitDiff.Menus;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Safety;
using cGitDiff.Settings;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Toasts;
using cGitDiff.Workspace;
using cGitDiff.Worktree;

namespace cGitDiff.Tests.Pickers;

/// <summary>The three picker view models of a shell test host: real classes over fakes of the git services.</summary>
public sealed record PickerSet(BranchPickerViewModel Branch, WorktreePickerViewModel Worktree, StashPickerViewModel Stash);

/// <summary>Builds the pickers for tests that only need the status bar to exist.</summary>
public static class PickerTestFactory
{
    public static PickerSet Create(FakeWorkspace workspace, IAppModeGate gate, IToastService toasts, IOperationRunner runner, ISettingsStore settings)
    {
        var dialogs = new PickerDialogs();
        var coordinator = new PickerCoordinator();
        var refs = new FakeRefService();
        var refCache = new PickerRefCache(refs, workspace);
        var safety = new SafetyGuard(settings, dialogs);
        var windows = new FakePickerWindows();
        var branchActions = new BranchActions(workspace, new FakeBranchService(), new FakeMergeService(), new FakeSyncService(), runner, dialogs, safety, toasts, new FakeNavigator(), windows, refCache, new FakePickerHistoryLog(), new cGitDiff.Tests.Shell.FakeOperationUndo());
        var status = new FakeStatusService();
        var monitor = new WorktreeActivityMonitor(workspace, new FakeWorktreeReader(), status, GitTestContext.Shared.Locator, new cGitDiff.Core.Repo.RepoStateReader(), toasts, TimeProvider.System);
        var worktreeActions = new WorktreeActions(workspace, new FakeWorktreeService(), status, GitTestContext.Shared.Locator, monitor, runner, dialogs, toasts, windows, new FakeLauncher(), refCache, new FakePickerHistoryLog(), new WorktreeFocusBroker());
        var stashes = new FakeStashService();
        var stashActions = new StashActions(workspace, stashes, runner, dialogs, safety, toasts, refCache, new EmptyServices());
        return new PickerSet(
            new BranchPickerViewModel(coordinator, workspace, gate, toasts, refCache, branchActions, safety, new List<IMenuRefContributor>()),
            new WorktreePickerViewModel(coordinator, workspace, gate, toasts, monitor, worktreeActions),
            new StashPickerViewModel(coordinator, workspace, gate, toasts, stashes, stashActions, TimeProvider.System));
    }

    private sealed class EmptyServices : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}
