using System.Text;
using cGitDiff.Core.Merge;
using cGitDiff.Core.Repo;
using cGitDiff.Core.Sync;
using cGitDiff.Tests.Ops;

namespace cGitDiff.Tests.Sync;

/// <summary>A pull can be cancelled while it fetches, reports what landed, and always lets the merge step finish.</summary>
public sealed class SyncPullCancelTests : SyncRemoteFixture, IAsyncLifetime
{
    private const string FetchStarted = "fetch-started";
    private const string MergeStarted = "merge-started";

    private readonly GitTestGate gate = new();

    public Task InitializeAsync()
    {
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        gate.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Cancelling_during_the_fetch_kills_it_and_reports_that_nothing_landed()
    {
        TeammatePushes("theirs.txt");
        GitObjectId head = Repo.Head;
        GateTheFetch();
        RepoContext context = await Ops.OpenAsync(Repo);
        using var cts = new CancellationTokenSource();
        var phases = new PhaseLog();
        Task<MergeOperationOutcome> pull = Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, false) { Phases = phases }, null, cts.Token);
        await gate.MarkerAsync(FetchStarted);

        await cts.CancelAsync();

        SyncPullCancelledException cancelled = await Assert.ThrowsAsync<SyncPullCancelledException>(() => pull.WaitAsync(GitTestGate.WaitLimit));
        Assert.False(cancelled.UpstreamMoved);
        Assert.Equal([SyncPullPhase.Fetching], phases.Seen);
        Assert.Equal(head, Repo.Head);
        Assert.False(File.Exists(Path.Combine(Repo.Path, ".git", "index.lock")));
        Assert.Equal(RepoStateKind.None, (await Ops.States.ReadAsync(context, CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task A_cancel_that_arrives_after_the_fetch_finished_stops_before_the_merge_and_says_the_upstream_moved()
    {
        GitObjectId theirs = TeammatePushes("theirs.txt");
        GitObjectId head = Repo.Head;
        using var cts = new CancellationTokenSource();
        var clients = new OpsDecoratedClients(
            Ops.Context.Clients,
            async (request, run) =>
            {
                try
                {
                    return await run();
                }
                finally
                {
                    if (request.Args.Count > 0 && request.Args[0] == "fetch")
                    {
                        await cts.CancelAsync();
                    }
                }
            });
        var sync = new SyncService(clients, new MergeOperationRunner(clients, new MergeProbe(clients, Ops.States)));
        RepoContext context = await Ops.OpenAsync(Repo);

        SyncPullCancelledException cancelled = await Assert.ThrowsAsync<SyncPullCancelledException>(() => sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, false), null, cts.Token));

        Assert.True(cancelled.UpstreamMoved);
        Assert.Equal(head, Repo.Head);
        Assert.Equal(theirs, GitObjectId.Parse(Repo.Git("rev-parse", "origin/main")));
    }

    [Fact]
    public async Task A_cancel_before_anything_starts_is_a_pull_cancelled_that_changed_nothing()
    {
        TeammatePushes("theirs.txt");
        GitObjectId head = Repo.Head;
        RepoContext context = await Ops.OpenAsync(Repo);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        SyncPullCancelledException thrown = await Assert.ThrowsAsync<SyncPullCancelledException>(() => Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, false), null, cancelled.Token));

        Assert.False(thrown.UpstreamMoved);
        Assert.Equal(head, Repo.Head);
    }

    [Fact]
    public async Task A_cancel_during_the_merge_step_is_ignored_and_the_pull_reports_what_it_did()
    {
        GitObjectId theirs = TeammatePushes("theirs.txt");
        GateTheMerge();
        RepoContext context = await Ops.OpenAsync(Repo);
        using var cts = new CancellationTokenSource();
        var phases = new PhaseLog();
        Task<MergeOperationOutcome> pull = Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.FfOnly, false) { Phases = phases }, null, cts.Token);
        await gate.MarkerAsync(MergeStarted);

        await cts.CancelAsync();

        Assert.False(pull.IsCompleted, "The merge ends only when it is released, so the cancel stopped it.");
        gate.Open(GitTestGate.Release);
        MergeOperationOutcome outcome = await pull.WaitAsync(GitTestGate.WaitLimit);
        Assert.Equal(MergeOperationOutcome.Completed, outcome);
        Assert.Equal(theirs, Repo.Head);
        Assert.Equal([SyncPullPhase.Fetching, SyncPullPhase.Integrating], phases.Seen);
    }

    [Fact]
    public async Task A_pull_reports_the_fetch_and_then_the_merge_step()
    {
        TeammatePushes("theirs.txt");
        RepoContext context = await Ops.OpenAsync(Repo);
        var phases = new PhaseLog();

        await Ops.Sync.PullAsync(context, new SyncPullRequest(SyncPullMode.Merge, false) { Phases = phases }, null, CancellationToken.None);

        Assert.Equal([SyncPullPhase.Fetching, SyncPullPhase.Integrating], phases.Seen);
    }

    [Fact]
    public void Only_the_fetching_phase_can_be_cancelled_and_the_other_says_why_not()
    {
        Assert.True(SyncPullPhase.Fetching.CanCancel());
        Assert.Null(SyncPullPhase.Fetching.CancelDisabledReason());
        Assert.False(SyncPullPhase.Integrating.CanCancel());
        Assert.Equal(SyncPullPhaseCancel.IntegratingReason, SyncPullPhase.Integrating.CancelDisabledReason());
    }

    // The remote's upload-pack runs this script, which stalls until the test releases it.
    private void GateTheFetch()
    {
        string script = Path.Combine(Repo.Root, "gated-upload-pack.sh");
        File.WriteAllText(script, $"#!/bin/sh\nGATE_DIR=\"{gate.FolderPath}\"\ntouch \"$GATE_DIR/{FetchStarted}\"\n{GitTestGate.WaitForRelease}\nexec git-upload-pack \"$@\"\n", new UTF8Encoding(false));
        Repo.Git("config", "remote.origin.uploadpack", script.Replace('\\', '/'));
    }

    // The post-merge hook runs after the fast-forward, while git still has the merge step open.
    private void GateTheMerge()
    {
        string hook = Path.Combine(Repo.Path, ".git", "hooks", "post-merge");
        File.WriteAllText(hook, $"#!/bin/sh\nGATE_DIR=\"{gate.FolderPath}\"\ntouch \"$GATE_DIR/{MergeStarted}\"\n{GitTestGate.WaitForRelease}\n", new UTF8Encoding(false));
    }

    private sealed class PhaseLog : IProgress<SyncPullPhase>
    {
        public List<SyncPullPhase> Seen { get; } = [];

        public void Report(SyncPullPhase value)
        {
            Seen.Add(value);
        }
    }
}
