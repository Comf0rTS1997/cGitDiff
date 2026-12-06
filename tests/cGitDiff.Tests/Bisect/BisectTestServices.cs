using cGitDiff.Core.Bisect;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Stash;

namespace cGitDiff.Tests.Bisect;

/// <summary>The bisect services wired over the isolated test git, the way the real container wires them.</summary>
public sealed class BisectTestServices
{
    public BisectTestServices(GitTestContext context)
    {
        Context = context;
        States = new RepoStateReader();
        var probe = new MergeProbe(context.Clients, States);
        var runner = new MergeOperationRunner(context.Clients, probe);
        Stashes = new StashService(context.Clients, runner);
        Autostash = new BisectAutostash(Stashes, States);
        Reader = new BisectStateReader(context.Clients, States);
        Service = new BisectService(context.Clients, States, Reader, Autostash);
    }

    public GitTestContext Context { get; }

    public RepoStateReader States { get; }

    public StashService Stashes { get; }

    public BisectAutostash Autostash { get; }

    public BisectStateReader Reader { get; }

    public BisectService Service { get; }

    public static BisectTestServices Create()
    {
        return new BisectTestServices(GitTestContext.Shared);
    }

    public Task<RepoContext> OpenAsync(TempRepo repo)
    {
        return Context.OpenAsync(repo.Path);
    }

    /// <summary>Marks the checked-out commit from the oracle until the bisect stops testing; the guard stops a loop that never ends.</summary>
    public async Task<BisectState> MarkUntilDoneAsync(RepoContext context, TempRepo repo, BisectState state)
    {
        const int MarkLimit = 64;
        int marks = 0;

        while (state.Phase == BisectPhase.Testing)
        {
            Assert.True(++marks < MarkLimit, "The bisect did not finish.");
            BisectVerdict verdict = BisectScenario.IsBad(repo, state.Test) ? BisectVerdict.Bad : BisectVerdict.Good;
            state = await Service.MarkAsync(context, verdict, null, CancellationToken.None);
        }

        return state;
    }
}
