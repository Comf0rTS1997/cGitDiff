using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Sync;

public sealed class SyncPushCancelTests : SyncRemoteFixture
{
    private static readonly SyncPushRequest PushMain = new("origin", "main", false, false, false);

    [Fact]
    public async Task A_cancel_that_arrives_after_git_finished_the_push_is_not_reported_as_cancelled()
    {
        Repo.CommitFile("b.txt", "b\n", "second");
        SyncService sync = SyncThatCancelsPush(afterGitRan: true);
        RepoContext context = await Ops.OpenAsync(Repo);

        await sync.PushAsync(context, PushMain, null, CancellationToken.None);

        Assert.Equal(Repo.Head.ToString(), Origin.Git("rev-parse", "main"));
    }

    [Fact]
    public async Task A_cancel_that_stopped_the_push_before_it_landed_is_still_reported_as_cancelled()
    {
        Repo.CommitFile("b.txt", "b\n", "second");
        string published = Origin.Git("rev-parse", "main");
        SyncService sync = SyncThatCancelsPush(afterGitRan: false);
        RepoContext context = await Ops.OpenAsync(Repo);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sync.PushAsync(context, PushMain, null, CancellationToken.None));

        Assert.Equal(published, Origin.Git("rev-parse", "main"));
    }

    private SyncService SyncThatCancelsPush(bool afterGitRan)
    {
        var clients = new OpsDecoratedClients(
            Ops.Context.Clients,
            async (request, run) =>
            {
                bool isPush = request.Args.Count > 0 && request.Args[0] == "push";

                if (isPush && !afterGitRan)
                {
                    throw new OperationCanceledException();
                }

                GitResult result = await run();
                return isPush ? throw new OperationCanceledException() : result;
            });
        return new SyncService(clients, new MergeOperationRunner(clients, new MergeProbe(clients, Ops.States)));
    }
}
