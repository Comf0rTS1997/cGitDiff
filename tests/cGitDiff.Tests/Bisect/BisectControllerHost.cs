using cGitDiff.AppModes;
using cGitDiff.Bisect;
using cGitDiff.Core.Bisect;
using cGitDiff.Core.Repo;
using cGitDiff.Operations;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Shell;

namespace cGitDiff.Tests.Bisect;

/// <summary>An IBisectService the test scripts: what it reads, what each step returns, and what it was asked to do.</summary>
public sealed class FakeBisectService : IBisectService
{
    public BisectState? Current { get; set; }

    public BisectPlan? Plan { get; set; }

    public BisectState? Next { get; set; }

    public BisectEndResult EndResult { get; set; } = new("main", BisectStashOutcome.NotUsed, null);

    public BisectStashRestore RestoreResult { get; set; } = new(BisectStashOutcome.NotUsed, null);

    public Exception? PlanFailure { get; set; }

    public Exception? StepFailure { get; set; }

    public Exception? EndFailure { get; set; }

    public int Reads { get; private set; }

    public List<string> Calls { get; } = [];

    public Task<BisectState?> ReadAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Reads++;
        return Task.FromResult(Current);
    }

    public Task<BisectPlan> PlanBetweenAsync(RepoContext repo, GitObjectId first, GitObjectId second, CancellationToken cancellationToken)
    {
        Calls.Add($"plan-between {first} {second}");
        return Planned();
    }

    public Task<BisectPlan> PlanAsync(RepoContext repo, GitObjectId good, GitObjectId bad, CancellationToken cancellationToken)
    {
        Calls.Add($"plan {good} {bad}");
        return Planned();
    }

    public Task<BisectState> StartAsync(RepoContext repo, GitObjectId good, GitObjectId bad, CancellationToken cancellationToken)
    {
        Calls.Add($"start {good} {bad}");
        return Stepped();
    }

    public Task<BisectState> MarkAsync(RepoContext repo, BisectVerdict verdict, GitObjectId? rev, CancellationToken cancellationToken)
    {
        Calls.Add($"mark {verdict} {rev?.ToString() ?? "-"}");
        return Stepped();
    }

    public Task<BisectEndResult> EndAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Calls.Add("end");
        return EndFailure is null ? Task.FromResult(EndResult) : Task.FromException<BisectEndResult>(EndFailure);
    }

    public Task<BisectStashRestore> RestoreStashAsync(RepoContext repo, CancellationToken cancellationToken)
    {
        Calls.Add("restore-stash");
        return Task.FromResult(RestoreResult);
    }

    private Task<BisectPlan> Planned()
    {
        return PlanFailure is null ? Task.FromResult(Plan!) : Task.FromException<BisectPlan>(PlanFailure);
    }

    private Task<BisectState> Stepped()
    {
        if (StepFailure is not null)
        {
            return Task.FromException<BisectState>(StepFailure);
        }

        Current = Next;
        return Task.FromResult(Next!);
    }
}

/// <summary>A bisect controller over fakes and a real runner, session and gate; every fake finishes at once, so a command is done when it returns.</summary>
public sealed class BisectControllerHost : IDisposable
{
    public BisectControllerHost()
    {
        Service = new FakeBisectService();
        Session = new BisectSession();
        Gate = new AppModeGate();
        Workspace = new FakeWorkspace();
        Dialogs = new FakeDialogService();
        Toasts = new FakeToastService();
        Navigator = new FakeNavigator();
        Runner = new OperationRunner(Workspace, Dialogs, Toasts, new FakeAutostash(), new FakeUiDispatcher());
        Monitor = new FakeRepoMonitor();
        Controller = new BisectController(Service, Session, Gate, Workspace, Runner, Dialogs, Toasts, Navigator, new FakeLogService());
        Workspace.Focus(FakeWorkspace.MakeRepo("bisect-repo"));
    }

    public FakeBisectService Service { get; }

    public BisectSession Session { get; }

    public AppModeGate Gate { get; }

    public FakeWorkspace Workspace { get; }

    public FakeDialogService Dialogs { get; }

    public FakeToastService Toasts { get; }

    public FakeNavigator Navigator { get; }

    public OperationRunner Runner { get; }

    public FakeRepoMonitor Monitor { get; }

    public BisectController Controller { get; }

    public RepoContext Repo => Workspace.Repo!;

    public static BisectPlan SamplePlan()
    {
        return new BisectPlan(
            BisectTestStates.Header(BisectTestStates.Good, "the good one", "Bo", BisectTestStates.BadTime),
            BisectTestStates.Header(BisectTestStates.Bad, "the bad one", "Ada", BisectTestStates.BadTime),
            3,
            2);
    }

    /// <summary>Puts the window in bisect mode as a finished start would.</summary>
    public async Task StartedAsync(BisectState state)
    {
        Service.Plan = SamplePlan();
        Service.Next = state;
        await Controller.StartFromAsync(BisectTestStates.Good, BisectTestStates.Bad);
        Service.Calls.Clear();
        Navigator.Visits.Clear();
        Toasts.Toasts.Clear();
    }

    public void Dispose()
    {
        Controller.Dispose();
    }
}
