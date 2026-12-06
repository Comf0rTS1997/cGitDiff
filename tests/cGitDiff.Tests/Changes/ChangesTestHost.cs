using cGitDiff.AppModes;
using cGitDiff.Changes;
using cGitDiff.Core.Diff;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Staging;
using cGitDiff.Core.Status;
using cGitDiff.Diff;
using cGitDiff.Core.Stash;
using cGitDiff.Operations;
using cGitDiff.Picker;
using cGitDiff.Reflog;
using cGitDiff.Safety;
using cGitDiff.Stash;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Stash;
using cGitDiff.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.Changes;

/// <summary>Wires the Changes services over fakes of everything they call, with a real settings store, operation runner and safety guard.</summary>
public sealed class ChangesTestHost : IDisposable
{
    private readonly string folder = TempDirectory.Create("changes");
    private readonly SettingsHolder settings;
    private readonly IStatusService statusService;
    private readonly IStagingService stagingService;
    private readonly IDiffService diffService;
    private readonly IStashService stashService;

    public ChangesTestHost()
        : this(null, null, null, null)
    {
    }

    private ChangesTestHost(IStatusService? status, IStagingService? staging, IDiffService? diffs, IStashService? stashes)
    {
        statusService = status ?? Status;
        stagingService = staging ?? Staging;
        diffService = diffs ?? Diffs;
        stashService = stashes ?? Stash;
        settings = new SettingsHolder(folder);
        Workspace = new FakeWorkspace();
        Workspace.Focus(FakeWorkspace.MakeRepo("changes-test-repo"));
        Gate = new AppModeGate();
        var viewState = new WorkspaceViewState(settings.Store);
        State = new ChangesStateStore(Workspace, viewState, settings.Store);
        Runner = new OperationRunner(Workspace, Dialogs, Toasts, new FakeAutostash(), new FakeUiDispatcher());
        Safety = new SafetyGuard(settings.Store, Dialogs);
        StashActions = new StashActions(Workspace, stashService, Runner, Dialogs, Safety, Toasts, new PickerRefCache(Refs, Workspace), new ServiceCollection().BuildServiceProvider());
        Operations = new ChangesOperations(Workspace, stagingService, StashActions, statusService, Runner, Safety, Dialogs, Toasts);
        Menus = new ChangesMenuFactory(Workspace, Operations, Clipboard, new ChangesLauncher(Launcher, Toasts), Navigator, [Contributor]);
        Hub = new ChangesCommandHub();
    }

    public FakeWorkspace Workspace { get; }

    /// <summary>Runs the Changes services over the given Core services, so a test can drive them against real git.</summary>
    public static ChangesTestHost OverCore(IStatusService status, IStagingService staging, IDiffService diffs)
    {
        return new ChangesTestHost(status, staging, diffs, null);
    }

    /// <summary>Also runs the stash service over real git, so a stash made from the page can be popped for real.</summary>
    public static ChangesTestHost OverCore(IStatusService status, IStagingService staging, IDiffService diffs, IStashService stashes)
    {
        return new ChangesTestHost(status, staging, diffs, stashes);
    }

    public FakeDialogService Dialogs { get; } = new();

    public FakeToastService Toasts { get; } = new();

    public FakeStatusService Status { get; } = new();

    public FakeLfsMarkProvider Lfs { get; } = new();

    /// <summary>The marks the diff view asks for, kept apart so the list's one-call-per-refresh count stays exact.</summary>
    public FakeLfsMarkProvider DiffLfs { get; } = new();

    public FakeStagingService Staging { get; } = new();

    public FakeStashService Stash { get; } = new();

    public FakeCommitService Commits { get; } = new();

    public FakeSyncService Sync { get; } = new();

    public FakeRefService Refs { get; } = new();

    public FakeDiffService Diffs { get; } = new();

    public FakeShellNavigator Navigator { get; } = new();

    public FakeExternalLauncher Launcher { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public FakeFileMenuContributor Contributor { get; } = new();

    public AppModeGate Gate { get; }

    public ChangesStateStore State { get; }

    public OperationRunner Runner { get; }

    public SafetyGuard Safety { get; }

    public StashActions StashActions { get; }

    public ChangesOperations Operations { get; }

    public ChangesMenuFactory Menus { get; }

    public ChangesCommandHub Hub { get; }

    public SettingsHolder Settings => settings;

    public RepoContext Repo => Workspace.Repo!;

    public FakeUndoService Undo { get; } = new();

    /// <summary>The faults the slide of every view model of this host reported.</summary>
    public StashTossFaultRecorder SlideFaults { get; } = new();

    public ChangesCommitUndo CommitUndo => new(Workspace, new RepoStateReader(), Refs, Undo, new ReflogUndoActions(Workspace, Undo, Dialogs, Safety, Runner, Toasts), Toasts);

    public ChangesCommitViewModel CreateCommit()
    {
        return new ChangesCommitViewModel(Workspace, Commits, Sync, Refs, Runner, Safety, Toasts, State, Operations, CommitUndo);
    }

    public ChangesDiffHost CreateDiffHost()
    {
        var requests = new ChangesDiffRequests(Workspace, new ChangesLauncher(Launcher, Toasts), Clipboard, new FakeFileDialogs(), Navigator, Toasts);
        var actions = new DiffFileActions(Clipboard, new FakeFileDialogs(), Launcher, Runner, new DiffExternalTool(GitTestContext.Shared.Clients), settings.Store);
        var diff = new DiffViewModel(diffService, new cGitDiff.Tests.Diff.FakeContentReader(), DiffLfs, settings.Store, Safety, actions, new DiffActiveView(), []);
        return new ChangesDiffHost(Workspace, settings.Store, Operations, requests, diff);
    }

    public ChangesViewModel CreateViewModel()
    {
        return new ChangesViewModel(
            Workspace,
            statusService,
            Lfs,
            new RepoStateReader(),
            State,
            Gate,
            Navigator,
            Menus,
            Operations,
            CreateDiffHost(),
            CreateCommit(),
            Hub,
            new ChangesSlide(SlideFaults));
    }

    public void Dispose()
    {
        settings.Dispose();
        TempDirectory.Delete(folder);
    }
}
