using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Core.Tag;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Sync;

/// <summary>Only network calls may be killed by a cancel; a pull touches the index and must be left to finish.</summary>
public sealed class SyncCancelOptInTests : SyncRemoteFixture
{
    [Fact]
    public async Task A_fetch_can_be_killed_by_a_cancel()
    {
        GitRequest fetch = await CaptureAsync("fetch", (sync, context) => sync.FetchAsync(context, new SyncFetchRequest("origin", false), null, CancellationToken.None));

        Assert.True(fetch.CancelKillsWrite);
        Assert.True(fetch.CancelKillsProcess);
    }

    [Fact]
    public async Task A_background_fetch_is_non_interactive_and_can_be_killed()
    {
        GitRequest fetch = await CaptureAsync("fetch", (sync, context) => sync.FetchAsync(context, new SyncFetchRequest(null, false) { NonInteractive = true }, null, CancellationToken.None));

        Assert.True(fetch.NonInteractive);
        Assert.True(fetch.CancelKillsWrite);
    }

    [Fact]
    public async Task A_branch_push_can_be_killed_by_a_cancel()
    {
        GitRequest push = await CaptureAsync("push", (sync, context) => sync.PushAsync(context, new SyncPushRequest("origin", "main", false, false, false), null, CancellationToken.None));

        Assert.True(push.CancelKillsWrite);
    }

    [Fact]
    public async Task A_tags_only_push_can_be_killed_by_a_cancel()
    {
        GitRequest push = await CaptureAsync("push", (sync, context) => sync.PushAsync(context, SyncPushRequest.ForTags("origin"), null, CancellationToken.None));

        Assert.True(push.CancelKillsWrite);
    }

    [Fact]
    public async Task The_fetch_step_of_a_pull_can_be_killed_by_a_cancel()
    {
        GitRequest fetch = await CaptureAsync("fetch", (sync, context) => sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, false), null, CancellationToken.None));

        Assert.True(fetch.CancelKillsWrite);
    }

    [Fact]
    public async Task The_merge_step_of_a_pull_cannot_be_killed_because_it_rewrites_the_index()
    {
        GitRequest merge = await CaptureAsync("merge", (sync, context) => sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, false), null, CancellationToken.None));

        Assert.False(merge.CancelKillsWrite);
        Assert.False(merge.CancelKillsProcess);
    }

    [Fact]
    public async Task The_rebase_step_of_a_pull_cannot_be_killed_either()
    {
        GitRequest rebase = await CaptureAsync("rebase", (sync, context) => sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Rebase, false), null, CancellationToken.None));

        Assert.False(rebase.CancelKillsProcess);
    }

    [Fact]
    public async Task A_tag_push_can_be_killed_by_a_cancel()
    {
        Repo.Tag("v1");
        var requests = new List<GitRequest>();
        OpsDecoratedClients clients = OpsDecoratedClients.Recording(Ops.Context.Clients, requests);
        RepoContext context = await Ops.OpenAsync(Repo);

        await new TagService(clients).PushAsync(context, "origin", "v1", null, CancellationToken.None);

        lock (requests)
        {
            Assert.True(requests.Single(r => r.Args.Count > 0 && r.Args[0] == "push").CancelKillsWrite);
        }
    }

    private async Task<GitRequest> CaptureAsync(string command, Func<SyncService, RepoContext, Task> run)
    {
        var requests = new List<GitRequest>();
        OpsDecoratedClients clients = OpsDecoratedClients.Recording(Ops.Context.Clients, requests);
        var sync = new SyncService(clients, new MergeOperationRunner(clients, new MergeProbe(clients, Ops.States)));
        RepoContext context = await Ops.OpenAsync(Repo);

        await run(sync, context);

        lock (requests)
        {
            return requests.First(r => r.Args.Count > 0 && r.Args[0] == command);
        }
    }
}
