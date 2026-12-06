using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Status;
using cGitDiff.Shell;
using cGitDiff.Tests.App;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Shell;

/// <summary>The monitor reads what git holds about an unfinished operation, and the bar words it, against real git.</summary>
public sealed class ShellRepoMonitorOperationTests : IDisposable
{
    private readonly OpsTestServices ops = OpsTestServices.Create();
    private readonly TempRepo repo = TempRepo.Init();
    private readonly FakeWorkspace workspace = new();
    private readonly ShellRepoMonitor monitor;

    public ShellRepoMonitorOperationTests()
    {
        var clients = ops.Context.Clients;
        monitor = new ShellRepoMonitor(workspace, new StatusService(clients), ops.States, new RepoOperationReader(clients), new FakeLogService(), clients, new FakeToastService());
    }

    public void Dispose()
    {
        monitor.Dispose();
        repo.Dispose();
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500 && !condition(); attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private async Task FocusAsync(RepoContext context, RepoStateKind kind)
    {
        workspace.Focus(context);
        await WaitForAsync(() => monitor.Current.State.Kind == kind);
    }

    [Fact]
    public async Task AStoppedRebase_ReachesTheSnapshotWithItsBranchOntoAndStoppedCommit_AndTheBarWordsThem()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        var mainTip = repo.Head;
        repo.Checkout("side");
        var sideTip = repo.Head;
        var context = await ops.OpenAsync(repo);
        await ops.Merges.RebaseAsync(context, "main", CancellationToken.None);

        await FocusAsync(context, RepoStateKind.Rebase);

        var snapshot = monitor.Current;
        Assert.Equal("side", snapshot.Operation.RebaseBranch);
        Assert.Equal(mainTip, snapshot.Operation.RebaseOnto!.Id);
        Assert.Equal(sideTip, snapshot.Operation.StoppedCommit!.Id);
        var text = ShellRepoStateBarTexts.InProgress(snapshot);
        Assert.Equal($"Rebase in progress — side onto {snapshot.Operation.RebaseOnto.ShortId}: applying 1 of 1 ({snapshot.Operation.StoppedCommit.ShortId} side edit). 1 file in conflict.", text.ToPlain());
        Assert.Equal([snapshot.Operation.RebaseOnto.ShortId, snapshot.Operation.StoppedCommit.ShortId], text.Runs.Where(run => run.IsMono).Select(run => run.Text));
        Assert.StartsWith(mainTip.ToString()[..7], snapshot.Operation.RebaseOnto.ShortId, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMergeWithConflicts_ReachesTheSnapshotWithTheMergedBranch_AndTheBarWordsIt()
    {
        OpsScenarios.DivergeOnOneFile(repo, "side");
        var context = await ops.OpenAsync(repo);
        await ops.Merges.MergeAsync(context, "side", MergeMode.NoFf, CancellationToken.None);

        await FocusAsync(context, RepoStateKind.Merge);

        var snapshot = monitor.Current;
        Assert.Equal("side", snapshot.Operation.MergeHeadName);
        var text = ShellRepoStateBarTexts.InProgress(snapshot);
        Assert.Equal("Merge in progress — side into main. 1 file in conflict.", text.ToPlain());
        Assert.DoesNotContain(text.Runs, run => run.IsMono);
    }

    [Fact]
    public async Task WithNothingInProgress_TheSnapshotCarriesNoDetails()
    {
        repo.CommitFile("a.txt", "1\n", "first");
        var context = await ops.OpenAsync(repo);

        workspace.Focus(context);
        await WaitForAsync(() => monitor.Current.HasRepo);

        Assert.Equal(RepoOperationDetails.None, monitor.Current.Operation);
    }
}
