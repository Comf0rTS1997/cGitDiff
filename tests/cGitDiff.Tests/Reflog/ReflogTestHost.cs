using cGitDiff.AppModes;
using cGitDiff.Core.Repo;
using cGitDiff.Operations;
using cGitDiff.Reflog;
using cGitDiff.Safety;
using cGitDiff.Tests.App;
using cGitDiff.Tests.History;
using cGitDiff.Tests.Ops;
using cGitDiff.Tests.Rebase;

namespace cGitDiff.Tests.Reflog;

/// <summary>The reflog and undo features over real git in a temp repository, with fakes for the window services.</summary>
public sealed class ReflogTestHost : IDisposable
{
    private readonly string settingsFolder = TempDirectory.Create("reflog-settings");
    private readonly SettingsHolder settings;

    public ReflogTestHost()
    {
        Ops = OpsTestServices.Create();
        Repo = TempRepo.Init();
        settings = new SettingsHolder(settingsFolder);
        Workspace = new FakeWorkspace();
        Dialogs = new RebaseScriptedDialogService();
        Toasts = new FakeToastService();
        var runner = new OperationRunner(Workspace, Dialogs, Toasts, new FakeAutostash(), new FakeUiDispatcher());
        var safety = new SafetyGuard(settings.Store, Dialogs);
        Runner = runner;
        Safety = safety;
        var refs = new RepoRefService(Ops.Context.Clients);
        Actions = new ReflogActions(Ops.Branches, Ops.Merges, refs, runner, Dialogs, safety, Toasts);
        Undo = new ReflogUndoActions(Workspace, Ops.Undo, Dialogs, safety, runner, Toasts);
        Log = HistoryServiceHarness.Create(Ops.Context).Service;
        Refs = refs;
    }

    public OpsTestServices Ops { get; }

    public TempRepo Repo { get; }

    public FakeWorkspace Workspace { get; }

    public RebaseScriptedDialogService Dialogs { get; }

    public FakeToastService Toasts { get; }

    public IOperationRunner Runner { get; }

    public ISafetyGuard Safety { get; }

    public AppModeGate Gate { get; } = new();

    public ReflogActions Actions { get; }

    public ReflogUndoActions Undo { get; }

    public cGitDiff.Core.History.IHistoryLogService Log { get; }

    public IRepoRefService Refs { get; }

    public void Dispose()
    {
        settings.Dispose();
        TempDirectory.Delete(settingsFolder);
        Repo.Dispose();
    }

    public async Task<RepoContext> OpenAsync()
    {
        var context = await Ops.OpenAsync(Repo);
        Workspace.Focus(context);
        return context;
    }

    public ReflogViewModel CreateViewModel()
    {
        return new ReflogViewModel(Log, Refs, Actions, TimeProvider.System, Gate);
    }
}
